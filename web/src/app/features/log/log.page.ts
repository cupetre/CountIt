import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, DaySummary, errorText, FoodEntry, isoDate, MEALS, MealType } from '../../core/api/api';
import { formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';
import { MacroBarComponent } from '../../shell/macro-bar.component';
import { QuickLogComponent } from './quick-log.component';

@Component({
  selector: 'app-log-page',
  imports: [DatePipe, FormsModule, IconComponent, MacroBarComponent, MatButtonModule, QuickLogComponent, RouterLink],
  template: `
    <header>
      <button mat-icon-button (click)="move(-1)" aria-label="Day before"><app-icon name="back" /></button>
      <h1>{{ isToday() ? 'Today' : (date() | date: 'EEE d MMM') }}</h1>
      <button mat-icon-button class="next" (click)="move(1)" [disabled]="isToday()" aria-label="Day after"><app-icon name="back" /></button>
    </header>

    @if (day(); as d) {
      @if (d.target; as t) {
        <section class="totals">
          <label class="gym">
            <input type="checkbox" [checked]="d.isTrainingDay" (change)="markGym(!d.isTrainingDay)" />
            Went to the gym
          </label>
          <app-macro-bar label="Protein" [eaten]="d.eaten.proteinG" [target]="t.proteinG" />
          <app-macro-bar label="Calories" [eaten]="d.eaten.kcal" [target]="t.kcal" unit="kcal" />
          <p class="muted small">Carbs {{ round(d.eaten.carbsG) }} / {{ t.carbsG }} g · Fat {{ round(d.eaten.fatG) }} / {{ t.fatG }} g</p>
        </section>
      } @else {
        <p class="muted">{{ round(d.eaten.kcal) }} kcal · {{ round(d.eaten.proteinG) }} g protein.
          <a routerLink="/more/settings">Set up your profile</a> for daily targets.</p>
      }

      @for (meal of meals; track meal) {
        @if (byMeal()[meal]; as entries) {
          <section>
            <h2>{{ meal }}</h2>
            <ul>
              @for (e of entries; track e.id) {
                <li>
                  <span>{{ e.name }}<small>{{ size(e) }} · {{ e.macros.incomplete ? 'nutrition unknown'
                    : round(e.macros.kcal) + ' kcal, ' + round(e.macros.proteinG) + ' g protein' }}</small></span>
                  <button type="button" class="star" [class.on]="starred().has(e.id)" [attr.aria-pressed]="starred().has(e.id)"
                          [attr.aria-label]="'Save ' + e.name + ' to favorites'" (click)="favorite(e)"><app-icon name="star" /></button>
                  <button mat-button (click)="remove(e)" [attr.aria-label]="'Remove ' + e.name">Remove</button>
                </li>
              }
            </ul>
            @if (saving() === meal) {
              <form class="save" (ngSubmit)="saveTemplate(meal)">
                <input type="text" name="templateName" maxlength="100" placeholder="Name, such as My oats"
                       aria-label="Name of the meal" [(ngModel)]="templateName" />
                <button mat-flat-button [disabled]="!templateName().trim()">Save</button>
              </form>
            } @else {
              <button mat-button (click)="saving.set(meal)">Save meal to favorites</button>
            }
          </section>
        }
      }
      @if (!d.entries.length) {
        <p>Nothing logged{{ isToday() ? ' yet today' : ' this day' }}. Tap “Ate it” in your inventory, or add food below.</p>
      }
    }

    <h2>Add food</h2>
    <app-quick-log [date]="date()" (logged)="load()" />
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    header { display: flex; align-items: center; justify-content: space-between; }
    .next app-icon { transform: scaleX(-1); }
    h1 { margin: 0; }
    .totals { display: grid; gap: 0.875rem; margin-top: 0.75rem; padding: 1rem; border-radius: 1rem; background: var(--mat-sys-surface-container); }
    .totals p { margin: 0; }
    .small { font-size: 0.875rem; }
    .gym { display: flex; align-items: center; gap: 0.5rem; color: var(--mat-sys-on-surface-variant); }
    .gym input { width: 1.125rem; height: 1.125rem; margin: 0; accent-color: var(--mat-sys-primary); }
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; justify-content: space-between; gap: 0.75rem; padding: 0.5rem 0;
         border-top: 1px solid var(--mat-sys-outline-variant); }
    small { display: block; color: var(--mat-sys-on-surface-variant); }
    li span { flex: 1; min-width: 0; }
    .star { flex: none; display: grid; place-items: center; width: 2.5rem; height: 2.5rem; padding: 0; border: 0; border-radius: 50%;
            background: none; color: var(--mat-sys-outline); cursor: pointer; }
    .star.on { color: var(--mat-sys-primary); --icon-fill: currentColor; }
    .save { display: flex; gap: 0.5rem; margin-top: 0.5rem; }
    .save input { flex: 1; min-width: 0; }
  `,
})
export class LogPage {
  private readonly api = inject(Api);
  private readonly quickLog = viewChild(QuickLogComponent);

  protected readonly meals = MEALS;
  protected readonly date = signal(isoDate());
  protected readonly isToday = computed(() => this.date() === isoDate());
  protected readonly day = signal<DaySummary | null>(null);
  protected readonly saving = signal<MealType | null>(null);
  protected readonly templateName = signal('');
  /** Entries saved to favorites while this page is open. */
  protected readonly starred = signal(new Set<string>());
  protected readonly error = signal('');
  protected readonly byMeal = computed(() => {
    const groups: Partial<Record<MealType, FoodEntry[]>> = {};
    for (const e of this.day()?.entries ?? []) (groups[e.mealType] ??= []).push(e);
    return groups;
  });
  protected readonly round = Math.round;
  protected readonly size = (e: FoodEntry) => formatQuantity(e.quantity, e.unit);

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    try {
      this.day.set(await this.api.day(this.date()));
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected move(days: number): void {
    const d = new Date(`${this.date()}T12:00:00`);
    d.setDate(d.getDate() + days);
    this.date.set(isoDate(d));
    void this.load();
  }

  protected async markGym(trained: boolean): Promise<void> {
    try {
      await this.api.markTraining(this.date(), trained);
      await this.load();
    } catch (err) {
      this.error.set(errorText(err));
    }
  }

  protected async remove(e: FoodEntry): Promise<void> {
    try {
      await this.api.removeEntry(e.id);
      await this.load();
    } catch (err) {
      this.error.set(errorText(err));
    }
  }

  protected async favorite(e: FoodEntry): Promise<void> {
    try {
      await this.api.saveFoodFavorite({ entryId: e.id });
      this.starred.update((s) => new Set(s).add(e.id));
      await this.quickLog()?.reloadFavorites();
    } catch (err) {
      this.error.set(errorText(err));
    }
  }

  protected async saveTemplate(meal: MealType): Promise<void> {
    try {
      await this.api.saveMealFavorite(this.templateName().trim(), this.date(), meal);
      this.saving.set(null);
      this.templateName.set('');
      await this.quickLog()?.reloadFavorites();
    } catch (err) {
      this.error.set(errorText(err));
    }
  }
}
