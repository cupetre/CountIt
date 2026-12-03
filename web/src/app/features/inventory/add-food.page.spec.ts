import { By } from '@angular/platform-browser';
import { render } from '../../testing/setup';
import { AddFoodPage } from './add-food.page';
import { BarcodeScannerComponent } from './barcode-scanner.component';

function open() {
  const page = render(AddFoodPage);
  const type = (name: string, value: string) => {
    const field = page.el.querySelector<HTMLInputElement | HTMLSelectElement>(`[name=${name}]`)!;
    field.value = value;
    field.dispatchEvent(new Event(field instanceof HTMLSelectElement ? 'change' : 'input'));
  };
  const add = async () => {
    await page.settle();
    page.find('button', 'Add food').click();
    await page.settle();
  };
  return { ...page, type, add };
}

describe('AddFoodPage', () => {
  it('adds food with only a name and an amount', async () => {
    const { add, el, http, settle, type } = open();
    await settle();
    type('name', 'Ajvar');
    type('quantity', '350');
    await add();

    const req = http.expectOne({ method: 'POST', url: '/api/inventory' });
    expect(req.request.body).toEqual({ name: 'Ajvar', quantity: 350, unit: 'G' });
    req.flush(null, { status: 201, statusText: 'Created' });
    await settle();
    expect(el.textContent).toContain('Added Ajvar, 350 g');
    expect(el.querySelector<HTMLInputElement>('[name=name]')!.value).toBe('');
  });

  it('cannot be sent without a name or amount', async () => {
    const { el, find, settle, type } = open();
    await settle();
    const button = find('button', 'Add food') as HTMLButtonElement;
    expect(button.disabled).toBe(true);
    type('name', 'Ajvar');
    await settle();
    expect(button.disabled).toBe(true);
    expect(el.querySelector('details')!.open).toBe(false);
  });

  it('sends the details that were filled in', async () => {
    const { add, find, http, settle, type } = open();
    await settle();
    type('name', 'Burek');
    type('quantity', '2');
    find('button', 'pieces').click();
    type('price', '5');
    type('labelExpiry', '2027-01-15');
    await settle();
    find('button', 'Freezer').click();
    await add();
    expect(http.expectOne('/api/inventory').request.body).toEqual({
      name: 'Burek', quantity: 2, unit: 'Pcs', price: 5, labelExpiry: '2027-01-15', location: 'Freezer',
    });
  });

  it('asks for all nutrition values or none', async () => {
    const { add, el, http, settle, type } = open();
    await settle();
    type('name', 'Ajvar');
    type('quantity', '350');
    type('kcal', '90');
    await add();
    http.expectNone('/api/inventory');
    expect(el.textContent).toContain('Fill in all four nutrition values');
  });

  async function scan(found: object | null) {
    const page = open();
    await page.settle();
    page.find('button', 'Scan barcode').click();
    await page.settle();
    page.fixture.debugElement.query(By.directive(BarcodeScannerComponent)).componentInstance.found.emit('4000000000010');
    const req = page.http.expectOne('/api/products/barcode/4000000000010');
    req.flush(found, found ? {} : { status: 404, statusText: 'Not found' });
    await page.settle();
    return page;
  }

  it('a scanned product fills in its name and size', async () => {
    const { add, http } = await scan({ id: 'p1', name: 'Skyr', brand: 'Milbona', packAmount: 400, packUnit: 'G' });
    await add();
    expect(http.expectOne('/api/inventory').request.body).toEqual({ productId: 'p1', quantity: 400, unit: 'G' });
  });

  it('an unknown barcode is sent along with the name you type', async () => {
    const { add, el, http, type } = await scan(null);
    expect(el.textContent).toContain('Type its name once');
    type('name', 'Domači ajvar');
    type('quantity', '350');
    await add();
    expect(http.expectOne('/api/inventory').request.body).toEqual({
      name: 'Domači ajvar', barcode: '4000000000010', quantity: 350, unit: 'G',
    });
  });

  it('changing the name of a scanned product makes it your own', async () => {
    const { add, http, type } = await scan({ id: 'p1', name: 'Wrong', brand: null, packAmount: 400, packUnit: 'G' });
    type('name', 'Right');
    await add();
    expect(http.expectOne('/api/inventory').request.body).toEqual({
      name: 'Right', barcode: '4000000000010', quantity: 400, unit: 'G',
    });
  });

  it('suggests products while you type', async () => {
    const { add, find, http, settle, type } = open();
    await settle();
    type('name', 'sky');
    await vi.waitFor(() =>
      http.expectOne((r) => r.url === '/api/products/search' && r.params.get('q') === 'sky')
        .flush([{ id: 'p1', name: 'Skyr', brand: 'Milbona', packAmount: 400, packUnit: 'G' }]),
    );
    await settle();
    find('button', 'Skyr').click();
    await add();
    expect(http.expectOne('/api/inventory').request.body).toEqual({ productId: 'p1', quantity: 400, unit: 'G' });
  });

  const skyr = {
    id: 'p1', name: 'Skyr', brand: null, category: 'Dairy', packAmount: 400, packUnit: 'G', gramsPerPiece: null,
    per100: { kcal: 63, proteinG: 11, carbsG: 4, fatG: 0.2, fiberG: null, sugarG: 4, saltG: 0.1 },
  };
  const value = (el: HTMLElement, name: string) => el.querySelector<HTMLInputElement>(`[name=${name}]`)!.value;

  it('picking a food fills in its nutrition and shows what your amount holds', async () => {
    const { add, el, http } = await scan(skyr);
    expect(['kcal', 'protein', 'carbs', 'fat', 'category'].map((n) => value(el, n))).toEqual(['63', '11', '4', '0.2', 'Dairy']);
    expect(el.textContent).toContain('400 g: 252 kcal · 44 g protein · 16 g carbs · 1 g fat');
    await add();
    // Nothing was changed, so the shared product is used as it is.
    expect(http.expectOne('/api/inventory').request.body).toEqual({ productId: 'p1', quantity: 400, unit: 'G' });
  });

  it('sends nutrition you corrected', async () => {
    const { add, http, type } = await scan(skyr);
    type('kcal', '70');
    await add();
    expect(http.expectOne('/api/inventory').request.body.per100.kcal).toBe(70);
  });

  it('a different name drops the nutrition of the food you picked', async () => {
    const { el, settle, type } = await scan(skyr);
    type('name', 'Vinegar');
    await settle();
    expect([value(el, 'kcal'), value(el, 'category')]).toEqual(['', '']);
    expect(el.textContent).not.toContain('kcal ·');
  });
});
