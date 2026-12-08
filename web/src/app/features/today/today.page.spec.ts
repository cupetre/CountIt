import { render } from '../../testing/setup';
import { TodayPage } from './today.page';

const day = (change = {}) => ({
  date: '2026-12-02', isTrainingDay: false, target: { kcal: 2598, proteinG: 144, carbsG: 330, fatG: 78 },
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
