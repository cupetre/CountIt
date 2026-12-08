import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, BodyMetric, errorText, isoDate, Stats, Suggestion } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { TrendChartComponent } from './trend-chart.component';

type View = 'Today' | 'All' | 'Day';

const daysAgo = (n: number) => {
  const d = new Date();
  d.setDate(d.getDate() - n);
  return isoDate(d);
};

/** "Monday 7 December 2026" for a yyyy-mm-dd day. */
const longDate = (day: string) =>
  new Date(`${day}T12:00:00`).toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });

@Component({
  selector: 'app-progress-page',
  imports: [FormsModule, MatButtonModule, RouterLink, TrendChartComponent],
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

    <h2>Your stats</h2>
    @if (!showStats()) {
      <p class="muted">What you ate and spent, for today, a day you pick, or everything so far. Here when you want it.</p>
      <button mat-stroked-button (click)="openStats()">See my stats</button>
    } @else {
      <div class="choices" role="group" aria-label="Which days">
        @for (v of views; track v[0]) {
          <button type="button" [attr.aria-pressed]="view() === v[0]" (click)="show(v[0])">{{ v[1] }}</button>
        }
      </div>
      @if (view() === 'Day') {
        <label class="field pick">Day
          <input type="date" name="statsDay" [min]="since()" [max]="today" [ngModel]="pickedDay()" (ngModelChange)="pick($event)" />
        </label>
      }
      @if (stats(); as st) {
        <p class="muted range">{{ rangeText() }}</p>
        <dl>
          @if (view() === 'All') {
            <div><dt>Days with food logged</dt><dd>{{ st.loggedDays }}</dd></div>
          }
          @if (st.loggedDays) {
            <div><dt>{{ view() === 'All' ? 'An average logged day' : 'You ate' }}</dt>
              <dd>{{ st.avgKcal }} kcal · {{ st.avgProteinG }} g protein<br /><small>{{ st.avgCarbsG }} g carbs · {{ st.avgFatG }} g fat</small></dd></div>
          } @else {
            <div><dt>Food</dt><dd>Nothing logged</dd></div>
          }
          <div><dt>Spent on groceries</dt><dd>{{ st.spentEur.toFixed(2) }} €</dd></div>
          @for (s of st.byStore; track s.store) {
            <div class="sub"><dt>{{ s.store }}</dt><dd>{{ s.eur.toFixed(2) }} €</dd></div>
          }
        </dl>
        @if (view() !== 'All') {
          <a class="day-link" routerLink="/log" [queryParams]="{ date: shownDay() }">See {{ view() === 'Today' ? "today's" : "that day's" }} meals</a>
        }
      }
      <button mat-button type="button" class="hide" (click)="showStats.set(false)">Hide stats</button>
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
    .pick { margin-bottom: 0.75rem; }
    .range { margin: 0 0 0.25rem; font-size: 0.875rem; }
    .day-link { display: inline-block; margin-top: 0.75rem; font-weight: 600; }
    .hide { display: block; margin-top: 0.5rem; }
    small { color: var(--mat-sys-on-surface-variant); }
    dl { margin: 0; }
    dl div { display: flex; justify-content: space-between; gap: 1rem; padding: 0.5rem 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    dl .sub { padding-left: 1rem; font-size: 0.9375rem; color: var(--mat-sys-on-surface-variant); }
    dd { margin: 0; text-align: right; font-variant-numeric: tabular-nums; }
  `,
})
export class ProgressPage {
  private readonly api = inject(Api);
  private readonly auth = inject(AuthService);
  protected readonly today = isoDate();
  protected readonly views: [View, string][] = [['Today', 'Today'], ['All', 'All days'], ['Day', 'Pick a day']];
  protected readonly weights = signal<BodyMetric[]>([]);
  protected readonly weight = signal<number | null>(null);
  protected readonly suggestion = signal<Suggestion | null>(null);
  /** Stats stay closed until asked for. */
  protected readonly showStats = signal(false);
  protected readonly view = signal<View>('Today');
  protected readonly pickedDay = signal(isoDate());
  protected readonly stats = signal<Stats | null>(null);
  protected readonly error = signal('');
  /** Nothing to look back on before the account was made. */
  protected readonly since = computed(() => this.auth.user()?.since ?? this.today);
  protected readonly shownDay = computed(() => (this.view() === 'Day' ? this.pickedDay() : this.today));
  protected readonly rangeText = computed(() =>
    this.view() === 'All' ? `Since you started on ${longDate(this.since())}`
      : this.view() === 'Today' ? 'Today so far' : longDate(this.pickedDay()));

  constructor() {
    void this.load();
  }

  protected openStats(): void {
    this.showStats.set(true);
    void this.loadStats();
  }

  protected show(view: View): void {
    this.view.set(view);
    void this.loadStats();
  }

  protected pick(day: string): void {
    // A typed date outside the account's days snaps to the nearest one.
    if (!day) return;
    this.pickedDay.set(day < this.since() ? this.since() : day > this.today ? this.today : day);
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
    const [from, to] = this.view() === 'All' ? [this.since(), this.today] : [this.shownDay(), this.shownDay()];
    this.stats.set(null);
    try {
      const stats = await this.api.stats(from, to);
      // A slower answer for an earlier choice is dropped.
      const [nowFrom, nowTo] = this.view() === 'All' ? [this.since(), this.today] : [this.shownDay(), this.shownDay()];
      if (from === nowFrom && to === nowTo) this.stats.set(stats);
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
