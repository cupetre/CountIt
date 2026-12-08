import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, DaySummary, errorText, isoDate } from '../../core/api/api';

/** Protein and calories for one day only, such as a long hike or a lazy Sunday. The next day is back to usual. */
@Component({
  selector: 'app-day-target',
  imports: [FormsModule, MatButtonModule],
  template: `
    @if (open()) {
      <form (ngSubmit)="save()">
        <div class="row">
          <label class="field">Protein (g)
            <input type="number" name="dayProtein" min="0" max="500" step="1" inputmode="numeric" [(ngModel)]="protein" />
          </label>
          <label class="field">Calories (kcal)
            <input type="number" name="dayKcal" min="800" max="8000" step="10" inputmode="numeric" [(ngModel)]="kcal" />
          </label>
        </div>
        <p class="muted small">Only for {{ dayName() }}. Carbs make up the difference.</p>
        <div class="actions">
          <button mat-flat-button [disabled]="busy() || !kcal() || protein() === null">Save</button>
          <button mat-button type="button" (click)="open.set(false)">Cancel</button>
          @if (day().targetChangedForDay) {
            <button mat-button type="button" (click)="reset()">Back to my usual targets</button>
          }
        </div>
      </form>
    } @else {
      <p class="line">
        @if (day().targetChangedForDay) {
          <span class="muted small">Changed for {{ dayName() }} only.</span>
        }
        <button type="button" class="link" (click)="start()">{{ day().target ? 'Change for ' + dayName() : 'Set protein and calories for ' + dayName() }}</button>
      </p>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    :host { display: grid; gap: 0.5rem; }
    form { display: grid; gap: 0.75rem; }
    .row { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .row input { width: 100%; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.25rem; }
    p { margin: 0; }
    .small { font-size: 0.875rem; }
    .line { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 0.5rem; }
    .link { margin-left: auto; padding: 0.25rem 0; border: 0; background: none; color: var(--mat-sys-primary); font: inherit;
            font-weight: 600; cursor: pointer; }
  `,
})
export class DayTargetComponent {
  private readonly api = inject(Api);
  readonly day = input.required<DaySummary>();
  /** Saved or reset: the day needs loading again. */
  readonly changed = output<void>();

  protected readonly open = signal(false);
  protected readonly protein = signal<number | null>(null);
  protected readonly kcal = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly dayName = computed(() => (this.day().date === isoDate() ? 'today' : 'this day'));

  protected start(): void {
    this.protein.set(this.day().target?.proteinG ?? null);
    this.kcal.set(this.day().target?.kcal ?? null);
    this.error.set('');
    this.open.set(true);
  }

  protected save = () =>
    this.run(() => this.api.setDayTarget(this.day().date, Math.round(this.kcal()!), Math.round(this.protein()!)));

  protected reset = () => this.run(() => this.api.resetDayTarget(this.day().date));

  private async run(action: () => Promise<unknown>): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await action();
      this.open.set(false);
      this.changed.emit();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
