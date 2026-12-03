import { render } from '../../testing/setup';
import { RecipePage } from './recipe.page';

const recipe = {
  id: 'r1', title: 'Palačinke', servings: 4, minutes: 30, steps: ['Zmešaj.'], sourceUrl: null,
  ingredients: [{ text: '500 g moke', atHome: 'Flour' }, { text: '4 jajca', atHome: null }],
  perServing: { kcal: 520.4, proteinG: 18.2, carbsG: 90, fatG: 8, incomplete: true },
};

async function open() {
  const page = render(RecipePage, { id: 'r1' });
  page.http.expectOne('/api/recipes/r1').flush(recipe);
  await page.settle();
  return page;
}

describe('RecipePage', () => {
  it('shows what you have, what is missing and the nutrition', async () => {
    const { el } = await open();
    const items = [...el.querySelectorAll('.ingredients li')].map((li) => li.textContent);
    expect(items[0]).toContain('At home');
    expect(items[1]).toContain('Missing');
    expect(el.textContent).toContain('At least 520 kcal · 18 g protein');
  });

  it('asks again before deleting', async () => {
    const { find, http, settle } = await open();
    find('button', 'Delete').click();
    await settle();
    http.expectNone({ method: 'DELETE', url: '/api/recipes/r1' });
    find('button', 'Yes, delete').click();
    http.expectOne({ method: 'DELETE', url: '/api/recipes/r1' });
  });
});
