import { Component, computed, input } from '@angular/core';
import { BodyMetric } from '../../core/api/api';

const W = 320;
const H = 160;
const TOP = 24;

/** Daily weights as dots, and the 7-day average as a line, because single days swing with water and salt. */
@Component({
  selector: 'app-trend-chart',
  template: `
    @if (points().length) {
      <svg [attr.viewBox]="'0 0 ' + w + ' ' + h" role="img" [attr.aria-label]="summary()">
        <text x="0" [attr.y]="top - 8" class="axis">{{ max() }} kg</text>
        <text x="0" [attr.y]="h - 4" class="axis">{{ min() }} kg</text>
        <polyline [attr.points]="line()" />
        @for (p of dots(); track $index) {
          <circle [attr.cx]="p.x" [attr.cy]="p.y" r="3" />
        }
      </svg>
      <p class="muted">Dots are daily weights. The line is the 7-day average.</p>
    } @else {
      <p class="muted">Weigh yourself a few mornings a week to see your trend here.</p>
    }
  `,
  styles: `
    svg { width: 100%; height: auto; overflow: visible; }
    polyline { fill: none; stroke: var(--mat-sys-primary); stroke-width: 2.5; stroke-linejoin: round; }
    circle { fill: var(--mat-sys-on-surface-variant); opacity: 0.55; }
    .axis { fill: var(--mat-sys-on-surface-variant); font-size: 11px; }
    p { margin: 0.25rem 0 0; font-size: 0.875rem; }
  `,
})
export class TrendChartComponent {
  readonly points = input.required<BodyMetric[]>();
  protected readonly w = W;
  protected readonly h = H;
  protected readonly top = TOP;

  private readonly days = computed(() => this.points().map((p) => new Date(`${p.date}T12:00:00`).getTime() / 864e5));
  protected readonly min = computed(() => Math.floor(Math.min(...this.points().map((p) => p.weightKg)) - 0.5));
  protected readonly max = computed(() => Math.ceil(Math.max(...this.points().map((p) => p.weightKg)) + 0.5));

  private x(day: number): number {
    const days = this.days();
    const span = Math.max(1, days[days.length - 1] - days[0]);
    return 34 + ((day - days[0]) / span) * (W - 40);
  }

  private y(kg: number): number {
    return TOP + ((this.max() - kg) / Math.max(0.1, this.max() - this.min())) * (H - TOP - 12);
  }

  protected readonly dots = computed(() => this.points().map((p, i) => ({ x: this.x(this.days()[i]), y: this.y(p.weightKg) })));
  protected readonly line = computed(() =>
    this.points()
      .map((_, i) => {
        const day = this.days()[i];
        const week = this.points().filter((_, j) => this.days()[j] > day - 7 && this.days()[j] <= day);
        const average = week.reduce((s, q) => s + q.weightKg, 0) / week.length;
        return `${this.x(day).toFixed(1)},${this.y(average).toFixed(1)}`;
      })
      .join(' '),
  );
  protected readonly summary = computed(() => {
    const p = this.points();
    return `Weight from ${p[0].weightKg} kg to ${p[p.length - 1].weightKg} kg`;
  });
}
