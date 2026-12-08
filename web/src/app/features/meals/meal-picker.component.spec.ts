import { render } from '../../testing/setup';
import { MealPickerComponent } from './meal-picker.component';

const macros = (kcal: number, proteinG: number) => ({ kcal, proteinG, carbsG: 0, fatG: 0, incomplete: false });
const meal = (id: string, name: string, kcal: number, favoriteId: string | null = null) => ({
  id, name, englishName: null as string | null, place: null as string | null, macros: macros(kcal, 40), favoriteId, addedBy: 'a@example.test', editedBy: null, timesYouHadIt: 0, canDelete: false,
  ingredients: [
    { productId: 'p1', name: 'Chicken breast', quantity: 300, unit: 'G', macros: macros(360, 67) },
    { productId: null, name: 'Curry sauce', quantity: 50, unit: 'G', macros: { ...macros(0, 0), incomplete: true } },
  ],
});
const MEALS = [meal('m1', 'Chicken curry', 1090, 'f1'), meal('m2', 'Oats with banana', 420)];
const PLACES = [{ place: 'Cantina Que Pasa, Ljubljana', dishes: 31 }, { place: 'Pizzeria Atrij, Koper', dishes: 26 }];

async function open(inputs: Record<string, unknown> = { date: '2026-12-02', meal: 'Lunch' }, meals: object[] = MEALS) {
  const page = render(MealPickerComponent, inputs);
  await page.settle();
  page.http.expectOne('/api/meals').flush(meals);
  page.http.match('/api/meals/places').forEach((r) => r.flush(PLACES));
  await page.settle();
  return page;
}

describe('MealPickerComponent', () => {
  it('lists meals with their nutrition and main ingredients', async () => {
    const { el } = await open();
    expect(el.textContent).toContain('Chicken curry');
    expect(el.textContent).toContain('1090 kcal · 40 g protein');
    expect(el.textContent).toContain('chicken breast, curry sauce');
    expect(el.querySelector('button[aria-label="Keep Chicken curry in favorites"]')!.getAttribute('aria-pressed')).toBe('true');
    expect(el.textContent).not.toContain('From ');
  });

  it('a restaurant dish says where it is from', async () => {
    const { el } = await open(undefined, [{ ...meal('m3', 'Pizza Margerita', 1300), place: 'Pizzeria Atrij, Koper' }]);
    expect(el.textContent).toContain('From Pizzeria Atrij, Koper');
  });

  it('shows the English name under the Slovenian one', async () => {
    const { el } = await open(undefined, [{ ...meal('m3', 'Ocvrt riž z jajcem', 730), englishName: 'Egg fried rice' }]);
    expect(el.querySelector('.en')!.textContent).toContain('Egg fried rice');
  });

  it('browses one place, or the high-protein meals', async () => {
    const { el, find, http, settle } = await open();
    find('button', 'Pizzeria Atrij').click();
    const atrij = http.expectOne((r) => r.url === '/api/meals' && r.params.get('place') === 'Pizzeria Atrij, Koper');
    atrij.flush([{ ...meal('m3', 'Pizza Margerita', 1300), place: 'Pizzeria Atrij, Koper' }]);
    await settle();
    expect(el.textContent).toContain('Pizza Margerita');
    expect(el.textContent).not.toContain('Chicken curry');

    find('button', 'High protein').click();
    http.expectOne((r) => r.url === '/api/meals' && r.params.get('highProtein') === 'true' && !r.params.has('place')).flush([]);
    await settle();
    expect(el.textContent).toContain('Nothing here.');
  });

  it('the short list on Today only searches', async () => {
    const page = render(MealPickerComponent, { date: '2026-12-02', limit: 3 });
    await page.settle();
    page.http.expectOne('/api/meals').flush(MEALS);
    page.http.expectNone('/api/meals/places');
    await page.settle();
    expect(page.el.querySelector('[aria-label="Show meals"]')).toBeNull();
  });

  it('half a portion is logged as half', async () => {
    const { el, http, settle } = await open();
    el.querySelector<HTMLButtonElement>('button[aria-label="½ portion"]')!.click();
    await settle();
    el.querySelector<HTMLButtonElement>('button[aria-label="Add Oats with banana"]')!.click();
    const req = http.expectOne({ method: 'POST', url: '/api/meals/m2/log' });
    expect(req.request.body.portions).toBe(0.5);
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(el.querySelector('[role=status]')!.textContent).toContain('Added ½ × Oats with banana to lunch.');
  });

  it('searches as you type', async () => {
    vi.useFakeTimers();
    try {
      const page = render(MealPickerComponent, { date: '2026-12-02' });
      page.http.expectOne('/api/meals').flush(MEALS);
      page.http.match('/api/meals/places').forEach((r) => r.flush(PLACES));
      const box = page.el.querySelector<HTMLInputElement>('[name=mealSearch]')!;
      box.value = 'oats';
      box.dispatchEvent(new Event('input'));
      await vi.advanceTimersByTimeAsync(300);
      const req = page.http.expectOne((r) => r.url === '/api/meals' && r.params.get('q') === 'oats');
      req.flush([MEALS[1]]);
      await vi.advanceTimersByTimeAsync(0);
      page.fixture.detectChanges();
      expect(page.el.textContent).not.toContain('Chicken curry');
    } finally {
      vi.useRealTimers();
    }
  });

  it('the + adds one portion to the day and meal given', async () => {
    const { el, fixture, http, settle } = await open();
    let logged = 0;
    fixture.componentInstance.logged.subscribe(() => logged++);
    el.querySelector<HTMLButtonElement>('button[aria-label="Add Oats with banana"]')!.click();
    const req = http.expectOne({ method: 'POST', url: '/api/meals/m2/log' });
    expect(req.request.body).toEqual({ date: '2026-12-02', mealType: 'Lunch', portions: 1 });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(logged).toBe(1);
    expect(el.querySelector('[role=status]')!.textContent).toContain('Added Oats with banana to lunch.');
  });

  it('the star keeps a meal in favorites, and takes it out again', async () => {
    const { el, http, settle } = await open();
    const star = () => el.querySelector<HTMLButtonElement>('button[aria-label="Keep Oats with banana in favorites"]')!;
    star().click();
    http.expectOne({ method: 'POST', url: '/api/meals/m2/favorite' }).flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(star().getAttribute('aria-pressed')).toBe('true');
    star().click();
    http.expectOne({ method: 'DELETE', url: '/api/meals/m2/favorite' }).flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(star().getAttribute('aria-pressed')).toBe('false');
  });

  it('shows only a few when asked, with a way to see all', async () => {
    const { el } = await open({ date: '2026-12-02', limit: 1 });
    expect(el.textContent).not.toContain('Oats with banana');
    expect(el.textContent).toContain('See all 2 meals');
  });

  it('invites adding the first meal when there are none', async () => {
    const { el } = await open(undefined, []);
    expect(el.textContent).toContain('No meals yet');
  });
});
