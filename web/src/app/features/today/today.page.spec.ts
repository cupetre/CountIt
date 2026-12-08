import { isoDate } from '../../core/api/api';
import { render } from '../../testing/setup';
import { TodayPage } from './today.page';

const day = (change = {}) => ({
  date: isoDate(), isTrainingDay: false, target: { kcal: 2598, proteinG: 144, carbsG: 330, fatG: 78 },
  eaten: { kcal: 1200, proteinG: 70, carbsG: 120, fatG: 40, incomplete: false },
  remaining: { kcal: 1398, proteinG: 74, carbsG: 210, fatG: 38, incomplete: false }, entries: [], ...change,
});

async function open(summary: object) {
  const page = render(TodayPage);
  await page.settle();
  page.http.match((r) => r.url.startsWith('/api/days/')).forEach((r) => r.flush(summary));
  page.http.match('/api/inventory/use-soon').forEach((r) => r.flush([]));
  page.http.match((r) => r.url === '/api/body-metrics').forEach((r) => r.flush([]));
  await page.settle();
  return page;
}

describe('TodayPage', () => {
  it('shows rest day targets until you say you went to the gym', async () => {
    const { el } = await open(day());
    expect(el.textContent).toContain('Rest day');
    expect(el.textContent).toContain('70 / 144 g');
    expect(el.textContent).toContain('1200 / 2598 kcal');
  });

  it('marking a gym day saves it and loads the training targets', async () => {
    const { el, find, http, settle } = await open(day());
    const gym = find('button', 'I went to the gym');
    expect(gym.getAttribute('aria-pressed')).toBe('false');
    gym.click();
    const req = http.expectOne((r) => r.method === 'PUT' && /^\/api\/days\/\d{4}-\d\d-\d\d\/training$/.test(r.url));
    expect(req.request.body).toEqual({ trained: true });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    http.match((r) => r.url.startsWith('/api/days/')).forEach((r) => r.flush(day({ isTrainingDay: true })));
    http.match('/api/inventory/use-soon').forEach((r) => r.flush([]));
    await settle();
    expect(el.textContent).toContain('Gym day');
    expect(find('button', 'I went to the gym').getAttribute('aria-pressed')).toBe('true');
  });

  it('protein and calories can be changed for today only', async () => {
    const { el, find, http, settle } = await open(day());
    find('button', 'Change for today').click();
    await settle();
    const set = (name: string, value: string) => {
      const input = el.querySelector<HTMLInputElement>(`[name=${name}]`)!;
      expect(input.value).not.toBe('');
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    set('dayProtein', '180');
    set('dayKcal', '3000');
    await settle();
    find('button', 'Save').click();
    const req = http.expectOne((r) => r.method === 'PUT' && /^\/api\/days\/\d{4}-\d\d-\d\d\/target$/.test(r.url));
    expect(req.request.body).toEqual({ kcal: 3000, proteinG: 180 });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    http.match((r) => r.url.startsWith('/api/days/')).forEach((r) =>
      r.flush(day({ target: { kcal: 3000, proteinG: 180, carbsG: 395, fatG: 78 }, targetChangedForDay: true })));
    http.match('/api/inventory/use-soon').forEach((r) => r.flush([]));
    await settle();
    expect(el.textContent).toContain('1200 / 3000 kcal');
    expect(el.textContent).toContain('Changed for today only.');
  });

  it('a changed day can go back to the usual targets', async () => {
    const { find, http, settle } = await open(day({ targetChangedForDay: true }));
    find('button', 'Change for today').click();
    await settle();
    find('button', 'Back to my usual targets').click();
    http.expectOne((r) => r.method === 'DELETE' && /\/target$/.test(r.url));
  });

  it('asks for a profile when there are no targets yet', async () => {
    const { el } = await open(day({ target: null, remaining: null }));
    expect(el.textContent).toContain('Set up your profile');
  });

  it('asks for today’s weight until it is logged', async () => {
    const { el, find, http, settle } = await open(day());
    const input = el.querySelector<HTMLInputElement>('[name=weight]')!;
    input.value = '80.4';
    input.dispatchEvent(new Event('input'));
    await settle();
    find('button', 'Save weight').click();
    const req = http.expectOne({ method: 'POST', url: '/api/body-metrics' });
    expect(req.request.body.weightKg).toBe(80.4);
  });
});
