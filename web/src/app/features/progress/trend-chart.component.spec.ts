import { render } from '../../testing/setup';
import { TrendChartComponent } from './trend-chart.component';

describe('TrendChartComponent', () => {
  it('trend chart draws one point per entry and a 7-day line', () => {
    const points = Array.from({ length: 10 }, (_, i) => ({ date: `2026-11-${String(10 + i).padStart(2, '0')}`, weightKg: 80 - i * 0.1 }));
    const { el } = render(TrendChartComponent, { points });
    expect(el.querySelectorAll('circle').length).toBe(10);
    expect(el.querySelector('polyline')!.getAttribute('points')!.split(' ').length).toBe(10);
  });

  it('says what to do with no weights yet', () => {
    expect(render(TrendChartComponent, { points: [] }).el.textContent).toContain('Weigh yourself');
  });
});
