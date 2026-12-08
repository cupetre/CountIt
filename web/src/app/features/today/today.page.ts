import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, DaySummary, errorText, InventoryItem, isoDate } from '../../core/api/api';
import { Undo } from '../../core/undo';
import { IconComponent } from '../../shell/icon.component';
import { MacroBarComponent } from '../../shell/macro-bar.component';
import { Eaten, ItemListComponent } from '../inventory/item-list.component';
import { FavoritesComponent } from '../log/favorites.component';
import { DayTargetComponent } from './day-target.component';

const DISMISSED = 'pantry.weighPromptDismissed';

@Component({
  selector: 'app-today-page',
  imports: [DayTargetComponent, FavoritesComponent, FormsModule, IconComponent, ItemListComponent, MacroBarComponent, MatButtonModule, RouterLink],
  template: `
    <header>
      <div>
        <h1>Today</h1>
        @if (day(); as d) {
          <p class="muted">{{ d.isTrainingDay ? 'Gym day: a little more to eat' : 'Rest day' }}</p>
        }
      </div>
      <a routerLink="/more" aria-label="More"><app-icon name="more" /></a>
    </header>
    @if (day(); as d) {
      <button type="button" class="gym" [attr.aria-pressed]="d.isTrainingDay" [disabled]="marking()" (click)="markGym(!d.isTrainingDay)">
        @if (d.isTrainingDay) {
          <app-icon name="check" />
        }
        I went to the gym
      </button>
    }

    @if (day(); as d) {
      @if (d.target; as t) {
        <section class="targets">
          <app-macro-bar label="Protein" [eaten]="d.eaten.proteinG" [target]="t.proteinG" />
          <app-macro-bar label="Calories" [eaten]="d.eaten.kcal" [target]="t.kcal" unit="kcal" />
          @if (d.eaten.incomplete) {
            <p class="muted small">At least this much. Some foods have no nutrition yet.</p>
          }
          <app-day-target [day]="d" (changed)="load()" />
          <p class="links"><a routerLink="/log">See today's meals</a> · <a routerLink="/progress">Progress</a></p>
        </section>
      } @else {
        <section class="targets">
          <p>Set up your profile to get daily calorie and protein targets.</p>
          <a mat-stroked-button routerLink="/more/settings">Set up your profile</a>
          <app-day-target [day]="d" (changed)="load()" />
        </section>
      }
    }

    @if (askWeight()) {
      <form class="weigh" (ngSubmit)="saveWeight()">
        <label class="field">Today's weight (kg)
          <input type="number" name="weight" min="25" max="400" step="0.1" inputmode="decimal" [(ngModel)]="weight" />
        </label>
        <button mat-flat-button [disabled]="!weight()">Save weight</button>
        <button mat-button type="button" (click)="dismissWeight()">Not today</button>
      </form>
    }

    <app-favorites class="favorites" [date]="today" (logged)="load()" />

    <div class="actions">
      <a mat-flat-button routerLink="/log">Log food</a>
      <a mat-stroked-button routerLink="/scan">Scan receipt</a>
    </div>

    <h2>Use soon</h2>
    @if (items(); as soon) {
      @if (soon.length) {
        <app-item-list [items]="soon" (eaten)="eaten($event)" (removed)="load()" />
      } @else {
        <p class="muted">Nothing goes off in the next 3 days.</p>
      }
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    header { display: flex; justify-content: space-between; align-items: start; }
    header a { padding: 0.25rem; color: inherit; }
    h1 { margin: 0; }
    .gym { display: inline-flex; align-items: center; gap: 0.375rem; margin-top: 0.75rem; padding: 0.5rem 1rem;
           border: 1px solid var(--mat-sys-outline); border-radius: 999px; background: none; color: inherit; font: inherit;
           font-weight: 600; cursor: pointer; }
    .gym[aria-pressed='true'] { border-color: transparent; background: var(--mat-sys-primary-container);
                                color: var(--mat-sys-on-primary-container); }
    .targets { display: grid; gap: 1rem; margin-top: 1rem; padding: 1rem; border-radius: 1rem; background: var(--mat-sys-surface-container); }
    .targets p { margin: 0; }
    .small { font-size: 0.875rem; }
    .weigh { display: flex; flex-wrap: wrap; align-items: end; gap: 0.5rem; margin-top: 1rem; }
    .weigh input { width: 7rem; }
    .favorites { margin-top: 1.5rem; }
    .actions { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; margin-top: 1.25rem; }
  `,
})
export class TodayPage {
  private readonly api = inject(Api);
  private readonly undo = inject(Undo);
  protected readonly today = isoDate();

  protected readonly day = signal<DaySummary | null>(null);
  protected readonly items = signal<InventoryItem[] | null>(null);
  protected readonly askWeight = signal(false);
  protected readonly marking = signal(false);
  protected readonly weight = signal<number | null>(null);
  protected readonly error = signal('');

  constructor() {
    void this.load();
    void this.checkWeight();
  }

  protected eaten({ item, result }: Eaten): void {
    void this.load();
    this.undo.offer(item.name, 'Eaten', result, () => void this.load());
  }

  protected async load(): Promise<void> {
    try {
      const [day, items] = await Promise.all([this.api.day(this.today), this.api.useSoon()]);
      this.day.set(day);
      this.items.set(items);
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected async markGym(trained: boolean): Promise<void> {
    this.marking.set(true);
    try {
      await this.api.markTraining(this.today, trained);
      await this.load(); // a gym day has bigger targets
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.marking.set(false);
    }
  }

  protected async saveWeight(): Promise<void> {
    try {
      await this.api.weigh(this.today, this.weight()!);
      this.askWeight.set(false);
      await this.load(); // the first weight can create your targets
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected dismissWeight(): void {
    this.askWeight.set(false);
    try {
      localStorage.setItem(DISMISSED, this.today);
    } catch {
      // Private mode: it just asks again next time.
    }
  }

  private async checkWeight(): Promise<void> {
    let dismissed = false;
    try {
      dismissed = localStorage.getItem(DISMISSED) === this.today;
    } catch {
      // Same as not dismissed.
    }
    if (dismissed) return;
    const logged = await this.api.weights(this.today, this.today).catch(() => [{}]);
    this.askWeight.set(logged.length === 0);
  }
}
