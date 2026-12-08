import { item } from '../../testing/samples';
import { render } from '../../testing/setup';
import { ItemDetailPage } from './item-detail.page';

const detail = {
  item: item(), quantityInitial: 534, price: 5.33, perPack: { kcal: 600, proteinG: 120, carbsG: 0, fatG: 14, incomplete: false },
  proteinPerEuro: 22.5, favoriteId: null as string | null, purchases: [],
  product: { id: 'p1', name: 'Chicken breast', localName: null, brand: null, category: 'Poultry', nutriScore: null, nova: null,
    source: 'Usda', gramsPerPiece: null, proteinPer100Kcal: 18.8, packAmount: null, packUnit: null,
    per100: { kcal: 120, proteinG: 22.5, carbsG: 0, fatG: 2.6, fiberG: null, sugarG: null, saltG: null } },
};

describe('ItemDetailPage', () => {
  it('adds the food to favorites with 100 g, and takes it off again', async () => {
    const { find, http, settle } = render(ItemDetailPage, { id: 'i1' });
    await settle();
    http.expectOne('/api/inventory/i1').flush(detail);
    await settle();

    find('button', 'Add to favorites').click();
    const save = http.expectOne({ method: 'POST', url: '/api/favorites/food' });
    expect(save.request.body).toEqual({ productId: 'p1', quantity: 100, unit: 'G' });
    save.flush({});
    await settle();
    http.expectOne('/api/inventory/i1').flush({ ...detail, favoriteId: 'f1' });
    await settle();

    find('button', 'In your favorites').click();
    http.expectOne({ method: 'DELETE', url: '/api/favorites/f1' });
  });

  it('the food can be corrected', async () => {
    const { el, find, http, settle } = render(ItemDetailPage, { id: 'i1' });
    await settle();
    http.expectOne('/api/inventory/i1').flush(detail);
    await settle();
    find('button', 'Correct this food').click();
    await settle();
    const name = el.querySelector<HTMLInputElement>('[name=foodName]')!;
    expect(name.value).toBe('Chicken breast');
    name.value = 'Piščančji file';
    name.dispatchEvent(new Event('input'));
    await settle();
    find('button', 'Save').click();
    const req = http.expectOne({ method: 'PATCH', url: '/api/inventory/i1/food' });
    expect(req.request.body.name).toBe('Piščančji file');
    expect(req.request.body.per100.kcal).toBe(120);
  });
});
