import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, BodyMetric, errorText, isoDate, Stats, Suggestion } from '../../core/api/api';
import { TrendChartComponent } from './trend-chart.component';

const daysAgo = (n: number) => {
  const d = new Date();
  d.setDate(d.getDate() - n);
  return isoDate(d);
};

@Component({
  selector: 'app-progress-page',
  imports: [FormsModule, MatButtonModule, TrendChartComponent],
  template: `
    <h1>Progress</h1>

    <h2>Weight</h2>
    <app-trend-chart [points]="weights()" />
    <form class="weigh" (ngSubmit)="weigh()">
      <label class="field">Today (kg)
        <input type="number" name="weight" min="25" max="400" step="0.1" inputmode="decimal" [(ngModel)]="weight" />
      </label>
      <button mat-stroked-button [disabled]="!weight()">Save</button>
    </form>

    @if (suggestion(); as s) {
      <section class="suggestion">
        <h2>Time to adjust</h2>
        <p>{{ s.reason }}</p>
        <p class="muted">Pantry suggests {{ s.kcalDelta > 0 ? '+' : '' }}{{ s.kcalDelta }} kcal a day, taken from carbs.</p>
        <button mat-flat-button (click)="accept()">Change my targets</button>
      </section>
    }

    <h2>Stats</h2>
    <div class="choices" role="group" aria-label="Period">
      @for (n of [7, 30]; track n) {
        <button type="button" [attr.aria-pressed]="period() === n" (click)="period.set(n); loadStats()">Last {{ n }} days</button>
      }
    </div>
    @if (stats(); as st) {
      <dl>
        <div><dt>Spent on groceries</dt><dd>{{ st.spentEur.toFixed(2) }} €</dd></div>
        @for (s of st.byStore; track s.store) {
          <div class="sub"><dt>{{ s.store }}</dt><dd>{{ s.eur.toFixed(2) }} €</dd></div>
        }
        <div><dt>Thrown out</dt><dd>{{ st.wastedEur.toFixed(2) }} € · {{ st.wastedItems }} {{ st.wastedItems === 1 ? 'item' : 'items' }}</dd></div>
        <div><dt>Days logged</dt><dd>{{ st.loggedDays }}</dd></div>
        <div><dt>Days you hit protein</dt><dd>{{ st.proteinHitDays }} of {{ st.loggedDays }}</dd></div>
        <div><dt>Average a logged day</dt><dd>{{ st.avgKcal }} kcal · {{ st.avgProteinG }} g protein</dd></div>
      </dl>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    .weigh { display: flex; align-items: end; gap: 0.5rem; margin-top: 1rem; }
    .weigh input { width: 7rem; }
    .suggestion { margin-top: 1.5rem; padding: 1rem; border-radius: 1rem; background: var(--mat-sys-secondary-container); }
    .suggestion h2 { margin-top: 0; }
    .choices { margin-bottom: 0.75rem; }
    dl { margin: 0; }
    dl div { display: flex; justify-content: space-between; gap: 1rem; padding: 0.5rem 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    dl .sub { padding-left: 1rem; font-size: 0.9375rem; color: var(--mat-sys-on-surface-variant); }
    dd { margin: 0; text-align: right; font-variant-numeric: tabular-nums; }
  `,
})
export class ProgressPage {
  private readonly api = inject(Api);
  protected readonly weights = signal<BodyMetric[]>([]);
  protected readonly weight = signal<number | null>(null);
  protected readonly suggestion = signal<Suggestion | null>(null);
  protected readonly stats = signal<Stats | null>(null);
  protected readonly period = signal(7);
  protected readonly error = signal('');

  constructor() {
    void this.load();
    void this.loadStats();
  }

  private async load(): Promise<void> {
    try {
      const [weights, suggestion] = await Promise.all([this.api.weights(daysAgo(60), isoDate()), this.api.suggestion()]);
      this.weights.set(weights);
      this.suggestion.set(suggestion);
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected async loadStats(): Promise<void> {
    try {
      this.stats.set(await this.api.stats(daysAgo(this.period() - 1), isoDate()));
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected async weigh(): Promise<void> {
    try {
      await this.api.weigh(isoDate(), this.weight()!);
      this.weight.set(null);
      await this.load();
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected async accept(): Promise<void> {
    try {
      await this.api.acceptSuggestion();
      this.suggestion.set(null);
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
