import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { render } from '../../testing/setup';
import { MealFormPage } from './meal-form.page';

const type = (input: HTMLInputElement | HTMLSelectElement, value: string, event = 'input') => {
  input.value = value;
  input.dispatchEvent(new Event(event));
};

const SAVED = {
  id: 'm1', name: 'Chicken curry', englishName: null as string | null, place: null as string | null, favoriteId: null, addedBy: null as string | null, editedBy: null as string | null, timesYouHadIt: 0, canDelete: true,
  macros: { kcal: 1090, proteinG: 81.8, carbsG: 160, fatG: 10, incomplete: true },
  ingredients: [
    { productId: 'p1', name: 'Chicken breast', quantity: 300, unit: 'G', macros: { kcal: 360, proteinG: 67.5, carbsG: 0, fatG: 8, incomplete: false } },
    { productId: null, name: 'Curry sauce', quantity: 50, unit: 'G', macros: { kcal: 0, proteinG: 0, carbsG: 0, fatG: 0, incomplete: true } },
  ],
};

describe('MealFormPage', () => {
  it('a new meal is its name and ingredients with amounts, then it goes into the log', async () => {
    const { el, find, http, settle } = render(MealFormPage, { date: '2026-12-02', mealType: 'Lunch' });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    await settle();

    type(el.querySelector<HTMLInputElement>('[name=name]')!, 'Chicken curry');
    type(el.querySelector<HTMLInputElement>('[aria-label="Ingredient 1"]')!, 'Chicken breast');
    type(el.querySelector<HTMLInputElement>('[aria-label="Amount of ingredient 1"]')!, '300');
    type(el.querySelector<HTMLInputElement>('[aria-label="Ingredient 2"]')!, 'Curry sauce');
    type(el.querySelector<HTMLInputElement>('[aria-label="Amount of ingredient 2"]')!, '50');
    await settle();
    // Suggestions are asked for while typing; none come back here.
    for (const req of http.match((r) => r.url === '/api/products/search')) req.flush([]);

    find('button', 'Save and add to lunch').click();
    const save = http.expectOne({ method: 'POST', url: '/api/meals' });
    expect(save.request.body).toEqual({
      name: 'Chicken curry',
      place: null,
      englishName: null,
      ingredients: [
        { productId: null, name: 'Chicken breast', quantity: 300, unit: 'G' },
        { productId: null, name: 'Curry sauce', quantity: 50, unit: 'G' },
      ],
    });
    save.flush(SAVED);
    await settle();
    const log = http.expectOne({ method: 'POST', url: '/api/meals/m1/log' });
    expect(log.request.body).toEqual({ date: '2026-12-02', mealType: 'Lunch', portions: 1 });
    log.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(navigate).toHaveBeenCalledWith('/log');
  });

  it('picking a food from the list shows what it adds up to', async () => {
    const { el, http, settle } = render(MealFormPage);
    await settle();
    type(el.querySelector<HTMLInputElement>('[aria-label="Ingredient 1"]')!, 'rice');
    await new Promise((r) => setTimeout(r, 250));
    http.expectOne((r) => r.url === '/api/products/search' && r.params.get('q') === 'rice').flush([
      { id: 'p9', name: 'Rice', localName: 'Ориз', brand: null, category: 'Grains', gramsPerPiece: null, packAmount: null, packUnit: null,
        per100: { kcal: 365, proteinG: 7.1, carbsG: 80, fatG: 0.7, fiberG: null, sugarG: null, saltG: null } },
    ]);
    await settle();
    [...el.querySelectorAll<HTMLButtonElement>('.suggestions button')].find((b) => b.textContent?.includes('Rice'))!.click();
    await settle();
    type(el.querySelector<HTMLInputElement>('[aria-label="Amount of ingredient 1"]')!, '200');
    await settle();
    expect(el.textContent).toContain('One portion: 730 kcal · 14 g protein');
  });

  it('an existing meal can be corrected and deleted by whoever added it', async () => {
    const { el, find, http, settle } = render(MealFormPage, { id: 'm1' });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    await settle();
    http.expectOne('/api/meals/m1').flush(SAVED);
    await settle();
    expect(el.querySelector<HTMLInputElement>('[aria-label="Amount of ingredient 1"]')!.value).toBe('300');
    expect(el.textContent).toContain('360 kcal');

    // Twice the chicken counts twice.
    type(el.querySelector<HTMLInputElement>('[aria-label="Amount of ingredient 1"]')!, '600');
    await settle();
    expect(el.textContent).toContain('720 kcal');

    find('button', 'Delete meal').click();
    await settle();
    find('button', 'Delete').click();
    http.expectOne({ method: 'DELETE', url: '/api/meals/m1' }).flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(navigate).toHaveBeenCalledWith('/meals');
  });

  it('only the owner is shown who added and changed a meal', async () => {
    const { el, http, settle } = render(MealFormPage, { id: 'm1' });
    await settle();
    http.expectOne('/api/meals/m1').flush({ ...SAVED, addedBy: 'a@example.test', editedBy: 'b@example.test' });
    await settle();
    expect(el.textContent).toContain('Added by a@example.test, last changed by b@example.test. Only you see this.');
  });

  it('a dish from a restaurant says where from, and keeps it when saved', async () => {
    const { el, find, http, settle } = render(MealFormPage, { id: 'm1' });
    vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    await settle();
    http.expectOne('/api/meals/m1').flush({ ...SAVED, name: 'Pizza Margerita', englishName: 'Margherita pizza', place: 'Pizzeria Atrij, Koper' });
    await settle();
    expect(el.querySelector<HTMLInputElement>('[name=place]')!.value).toBe('Pizzeria Atrij, Koper');
    expect(el.querySelector<HTMLInputElement>('[name=englishName]')!.value).toBe('Margherita pizza');
    expect(el.textContent).toContain('Amounts guessed from the Pizzeria Atrij, Koper menu');

    find('button', 'Save').click();
    const save = http.expectOne({ method: 'PUT', url: '/api/meals/m1' });
    expect(save.request.body.place).toBe('Pizzeria Atrij, Koper');
    expect(save.request.body.englishName).toBe('Margherita pizza');
  });
});
