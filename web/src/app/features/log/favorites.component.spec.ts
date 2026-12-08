import { render } from '../../testing/setup';
import { FavoritesComponent } from './favorites.component';

const macros = (kcal: number, proteinG: number) => ({ kcal, proteinG, carbsG: 0, fatG: 0, incomplete: false });
const FAVORITES = [
  { id: 'm1', name: 'My oats', kind: 'Meal', macros: macros(420, 18),
    items: [{ productId: 'p1', name: 'Oats', quantity: 80, unit: 'G' }, { productId: 'p2', name: 'Banana', quantity: 1, unit: 'Pcs' }] },
  { id: 'f1', name: 'Skyr', kind: 'Food', macros: macros(126, 22), items: [{ productId: 'p3', name: 'Skyr', quantity: 200, unit: 'G' }] },
];

async function open(inputs: Record<string, unknown> = { date: '2026-12-02', meal: 'Lunch' }, favorites: object[] = FAVORITES) {
  const page = render(FavoritesComponent, inputs);
  await page.settle();
  page.http.expectOne('/api/favorites').flush(favorites);
  await page.settle();
  return page;
}

describe('FavoritesComponent', () => {
  it('shows meals and foods with their nutrition, and can show only one kind', async () => {
    const { el, find, settle } = await open();
    expect(el.textContent).toContain('My oats');
    expect(el.textContent).toContain('Meal · 2 foods');
    expect(el.textContent).toContain('126 kcal · 22 g protein');

    find('button', 'Foods').click();
    await settle();
    expect(el.textContent).toContain('Skyr');
    expect(el.textContent).not.toContain('My oats');

    find('button', 'Meals').click();
    await settle();
    expect(el.textContent).not.toContain('Skyr');
  });

  it('the + adds a favorite to the day and meal given', async () => {
    const { el, fixture, http, settle } = await open();
    let logged = 0;
    fixture.componentInstance.logged.subscribe(() => logged++);

    el.querySelector<HTMLButtonElement>('button[aria-label="Add Skyr"]')!.click();
    const req = http.expectOne((r) => r.method === 'POST' && r.url === '/api/favorites/f1/log');
    expect([req.request.params.get('date'), req.request.params.get('mealType')]).toEqual(['2026-12-02', 'Lunch']);
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();

    expect(logged).toBe(1);
    expect(el.querySelector('[role=status]')!.textContent).toContain('Added Skyr to lunch.');
  });

  it('a favorite can be taken off the list', async () => {
    const { el, find, http, settle } = await open();
    find('button', 'Edit').click();
    await settle();
    el.querySelector<HTMLButtonElement>('button[aria-label="Remove Skyr from favorites"]')!.click();
    http.expectOne({ method: 'DELETE', url: '/api/favorites/f1' }).flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    http.expectOne('/api/favorites').flush([FAVORITES[0]]);
    await settle();
    expect(el.textContent).not.toContain('Skyr');
  });

  it('explains how to get favorites when there are none', async () => {
    const { el } = await open(undefined, []);
    expect(el.textContent).toContain('Tap the star on a food');
  });
});
