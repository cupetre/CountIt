import { render } from '../../testing/setup';
import { QuickLogComponent } from './quick-log.component';

describe('QuickLogComponent', () => {
  it('quick log preview then confirm posts meal', async () => {
    const { el, find, http, settle } = render(QuickLogComponent, { date: '2026-12-02' });
    await settle();
    http.expectOne('/api/meal-templates').flush([]);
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

  it('a usual meal is logged with one tap', async () => {
    const { find, http, settle } = render(QuickLogComponent, { date: '2026-12-02' });
    await settle();
    http.expectOne('/api/meal-templates').flush([{ id: 't1', name: 'My oats', items: [] }]);
    await settle();
    find('button', 'My oats').click();
    expect(http.expectOne((r) => r.url === '/api/meal-templates/t1/log').request.params.get('mealType')).toBeTruthy();
  });
});
