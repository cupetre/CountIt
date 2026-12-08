import { render } from '../../testing/setup';
import { QuickLogComponent } from './quick-log.component';

describe('QuickLogComponent', () => {
  it('quick log preview then confirm posts meal', async () => {
    const { el, find, http, settle } = render(QuickLogComponent, { date: '2026-12-02' });
    await settle();
    http.expectOne('/api/favorites').flush([]);
    const box = el.querySelector<HTMLTextAreaElement>('[name=meal]')!;
    box.value = '2 eggs, 150 g chicken breast';
    box.dispatchEvent(new Event('input'));
    await settle();
    find('button', 'Read').click();
    http.expectOne('/api/food-log/preview').flush([
      { text: '2 eggs', foodName: 'Eggs', productId: 'p1', inventoryItemId: null, quantity: 2, unit: 'Pcs',
        macros: { kcal: 143, proteinG: 12.6, carbsG: 0.7, fatG: 9.5, incomplete: false } },
      { text: '150 g chicken breast', foodName: 'Chicken breast', productId: 'p2', inventoryItemId: 'i2', quantity: 150, unit: 'G',
        macros: { kcal: 180, proteinG: 34, carbsG: 0, fatG: 4, incomplete: false } },
    ]);
    await settle();
    expect(el.textContent).toContain('323 kcal');

    find('button', 'Log 2 foods').click();
    const req = http.expectOne({ method: 'POST', url: '/api/food-log' });
    expect(req.request.body.items).toEqual([
      { productId: 'p1', quantity: 2, unit: 'Pcs' },
      { inventoryItemId: 'i2', quantity: 150 },
    ]);
    expect(req.request.body.date).toBe('2026-12-02');
  });

  it('a favorite goes into the meal picked above it', async () => {
    const { el, http, settle } = render(QuickLogComponent, { date: '2026-12-01' });
    await settle();
    http.expectOne('/api/favorites').flush([{ id: 'f1', name: 'Skyr', kind: 'Food',
      macros: { kcal: 126, proteinG: 22, carbsG: 8, fatG: 0, incomplete: false },
      items: [{ productId: 'p3', name: 'Skyr', quantity: 200, unit: 'G' }] }]);
    const meal = el.querySelector<HTMLSelectElement>('[name=mealType]')!;
    meal.value = 'Snack';
    meal.dispatchEvent(new Event('change'));
    await settle();
    el.querySelector<HTMLButtonElement>('button[aria-label="Add Skyr"]')!.click();
    const req = http.expectOne((r) => r.url === '/api/favorites/f1/log');
    expect([req.request.params.get('date'), req.request.params.get('mealType')]).toEqual(['2026-12-01', 'Snack']);
  });

  it('a picked meal goes into the meal chosen above it', async () => {
    const { el, http, settle } = render(QuickLogComponent, { date: '2026-12-01' });
    await settle();
    http.expectOne('/api/favorites').flush([]);
    http.expectOne('/api/meals').flush([{ id: 'm1', name: 'Chicken curry with rice', ingredients: [], favoriteId: null,
      macros: { kcal: 1090, proteinG: 82, carbsG: 120, fatG: 25, incomplete: false },
      addedBy: 'a@example.test', editedBy: null, timesYouHadIt: 0, canDelete: true }]);
    const meal = el.querySelector<HTMLSelectElement>('[name=mealType]')!;
    meal.value = 'Lunch';
    meal.dispatchEvent(new Event('change'));
    await settle();
    el.querySelector<HTMLButtonElement>('button[aria-label="Add Chicken curry with rice"]')!.click();
    const req = http.expectOne({ method: 'POST', url: '/api/meals/m1/log' });
    expect(req.request.body).toEqual({ date: '2026-12-01', mealType: 'Lunch', portions: 1 });
  });
});
