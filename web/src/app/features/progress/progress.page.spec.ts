import { TestBed } from '@angular/core/testing';
import { isoDate } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { render } from '../../testing/setup';
import { ProgressPage } from './progress.page';

const STATS = { spentEur: 14.6, byStore: [{ store: 'Lidl', eur: 14.6 }], loggedDays: 1, avgKcal: 1500, avgProteinG: 150, avgCarbsG: 150, avgFatG: 40 };

async function open() {
  const page = render(ProgressPage);
  const auth = TestBed.inject(AuthService);
  const me = auth.loadMe();
  page.http.expectOne('/api/auth/me').flush({ id: 'u1', email: 'a@example.test', isOwner: false, since: '2026-11-20' });
  await me;
  await page.settle();
  page.http.match((r) => r.url === '/api/body-metrics').forEach((r) => r.flush([]));
  page.http.match('/api/targets/suggestion').forEach((r) => r.flush(null));
  await page.settle();
  return page;
}

const statsRequest = (page: Awaited<ReturnType<typeof open>>) => page.http.expectOne((r) => r.url === '/api/stats');

describe('ProgressPage stats', () => {
  it('stay closed until asked for, then show today', async () => {
    const page = await open();
    page.http.expectNone((r) => r.url === '/api/stats');
    expect(page.el.textContent).not.toContain('Spent on groceries');

    page.find('button', 'See my stats').click();
    const req = statsRequest(page);
    expect([req.request.params.get('from'), req.request.params.get('to')]).toEqual([isoDate(), isoDate()]);
    req.flush(STATS);
    await page.settle();
    expect(page.el.textContent).toContain('You ate1500 kcal · 150 g protein');
    expect(page.el.textContent).toContain("See today's meals");
  });

  it('all days count from the day the account was made', async () => {
    const page = await open();
    page.find('button', 'See my stats').click();
    statsRequest(page).flush(STATS);
    await page.settle();
    page.find('button', 'All days').click();
    const req = statsRequest(page);
    expect([req.request.params.get('from'), req.request.params.get('to')]).toEqual(['2026-11-20', isoDate()]);
    req.flush({ ...STATS, loggedDays: 12 });
    await page.settle();
    expect(page.el.textContent).toContain('Days with food logged12');
    expect(page.el.textContent).toContain('An average logged day');
  });

  it('a picked day can go back to the first day, not before', async () => {
    const page = await open();
    page.find('button', 'See my stats').click();
    statsRequest(page).flush(STATS);
    await page.settle();
    page.find('button', 'Pick a day').click();
    statsRequest(page).flush(STATS);
    await page.settle();

    const day = page.el.querySelector<HTMLInputElement>('[name=statsDay]')!;
    expect(day.min).toBe('2026-11-20');
    day.value = '2026-11-01';
    day.dispatchEvent(new Event('input'));
    const req = statsRequest(page);
    expect(req.request.params.get('from')).toBe('2026-11-20');
    req.flush({ ...STATS, loggedDays: 0 });
    await page.settle();
    expect(page.el.textContent).toContain('Nothing logged');
  });

  it('never scores anyone on hitting targets or throwing food out', async () => {
    const page = await open();
    page.find('button', 'See my stats').click();
    statsRequest(page).flush(STATS);
    await page.settle();
    expect(page.el.textContent).not.toMatch(/hit protein|Thrown out/);
  });
});
