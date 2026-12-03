import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { render } from '../../testing/setup';
import { RecipeFormPage } from './recipe-form.page';

const draft = { title: 'Palačinke', servings: 4, minutes: 30, ingredients: ['500 g moke', '4 jajca'], steps: ['Zmešaj.'], sourceUrl: 'https://okusno.je/x' };

async function open(inputs = {}) {
  const page = render(RecipeFormPage, inputs);
  await page.settle();
  const field = (name: string) => page.el.querySelector<HTMLInputElement>(`[name=${name}]`)!;
  const type = async (name: string, value: string) => {
    field(name).value = value;
    field(name).dispatchEvent(new Event('input'));
    await page.settle();
  };
  return { ...page, field, type };
}

describe('RecipeFormPage', () => {
  it('a pasted link fills in the recipe, which can then be saved', async () => {
    const { field, find, http, settle, type } = await open();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    await type('source', ' https://okusno.je/x ');
    find('button', 'Fill in').click();
    const read = http.expectOne('/api/recipes/read-link');
    expect(read.request.body).toEqual({ url: 'https://okusno.je/x' });
    read.flush(draft);
    await settle();
    expect(field('ingredients').value).toBe('500 g moke\n4 jajca');

    find('button', 'Save recipe').click();
    const save = http.expectOne('/api/recipes');
    expect(save.request.body).toEqual(draft);
    save.flush(null);
    await settle();
    expect(navigate).toHaveBeenCalledWith('/recipes');
  });

  it('anything else pasted is read as text', async () => {
    const { find, http, type } = await open();
    await type('source', 'Palačinke\n2 jajci');
    find('button', 'Fill in').click();
    expect(http.expectOne('/api/recipes/read-text').request.body).toEqual({ text: 'Palačinke\n2 jajci' });
  });

  it('says why a link could not be read', async () => {
    const { el, find, http, settle, type } = await open();
    await type('source', 'https://www.tiktok.com/x');
    find('button', 'Fill in').click();
    http.expectOne('/api/recipes/read-link').flush({ detail: 'Copy the caption.' }, { status: 422, statusText: 'x' });
    await settle();
    expect(el.textContent).toContain('Copy the caption.');
  });

  it('editing loads the recipe and saves over it', async () => {
    const { field, find, http, settle } = await open({ id: 'r1' });
    http.expectOne('/api/recipes/r1').flush({ ...draft, id: 'r1', ingredients: [{ text: '500 g moke', atHome: null }] });
    await settle();
    expect(field('title').value).toBe('Palačinke');
    find('button', 'Save recipe').click();
    expect(http.expectOne({ method: 'PUT', url: '/api/recipes/r1' }).request.body.ingredients).toEqual(['500 g moke']);
  });
});
