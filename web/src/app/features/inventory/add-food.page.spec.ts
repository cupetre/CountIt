import { render } from '../../testing/setup';
import { AddFoodPage } from './add-food.page';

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
});
