import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, OnInit, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, DaySummary, errorText, FoodEntry, isoDate, MEALS, MealType } from '../../core/api/api';
import { formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';
import { MacroBarComponent } from '../../shell/macro-bar.component';
import { DayTargetComponent } from '../today/day-target.component';
import { QuickLogComponent } from './quick-log.component';

@Component({
  selector: 'app-log-page',
  imports: [DatePipe, DayTargetComponent, FormsModule, IconComponent, MacroBarComponent, MatButtonModule, QuickLogComponent, RouterLink],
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
          <app-day-target [day]="d" (changed)="load()" />
        </section>
      } @else {
        <p class="muted">{{ round(d.eaten.kcal) }} kcal · {{ round(d.eaten.proteinG) }} g protein.
          <a routerLink="/more/settings">Set up your profile</a> for daily targets.</p>
        <app-day-target [day]="d" (changed)="load()" />
      }

      @for (meal of meals; track meal) {
        @if (byMeal()[meal]; as entries) {
          <section>
            <h2>{{ meal }}</h2>
            <ul>
              @for (e of entries; track e.id) {
                <li>
                  <div class="entry">
                    <span>{{ e.name }}<small>{{ size(e) }} · {{ nutrition(e) }}</small></span>
                    @if (!e.wholeMeal) {
                      <button type="button" class="star" [class.on]="starred().has(e.id)" [attr.aria-pressed]="starred().has(e.id)"
                              [attr.aria-label]="'Save ' + e.name + ' to favorites'" (click)="favorite(e)"><app-icon name="star" /></button>
                    }
                    <button mat-button (click)="startEdit(e)" [attr.aria-label]="'Change ' + e.name" [attr.aria-expanded]="editing() === e.id">Edit</button>
                  </div>
                  @if (editing() === e.id) {
                    <form class="edit" (ngSubmit)="saveEdit(e)">
                      <label class="field">
                        {{ e.wholeMeal ? 'Portions' : 'Amount (' + unitName(e) + ')' }}
                        <input type="number" name="editQuantity" min="0.1" step="any" inputmode="decimal" [(ngModel)]="editQuantity"
                               [disabled]="e.fromInventory" />
                      </label>
                      <label class="field">
                        Meal
                        <select name="editMeal" [(ngModel)]="editMeal">
                          @for (m of meals; track m) {
                            <option [value]="m">{{ m }}</option>
                          }
                        </select>
                      </label>
                      @if (e.fromInventory) {
                        <p class="muted small">From your pantry. To change the amount, remove it and eat it again from the pantry.</p>
                      }
                      <div class="edit-actions">
                        <button mat-flat-button [disabled]="!((editQuantity() ?? 0) > 0)">Save</button>
                        <button mat-button type="button" (click)="editing.set(null)">Cancel</button>
                        <button mat-button type="button" class="danger" (click)="remove(e)" [attr.aria-label]="'Remove ' + e.name">Remove</button>
                      </div>
                    </form>
                  }
                </li>
              }
            </ul>
            @if (saving() === meal) {
              <form class="save" (ngSubmit)="saveAsMeal(meal)">
                <input type="text" name="templateName" maxlength="100" placeholder="Name, such as Chicken curry with rice"
                       aria-label="Name of the meal" [(ngModel)]="templateName" />
                <button mat-flat-button [disabled]="!templateName().trim()">Save</button>
              </form>
            } @else if (canSaveAsMeal(entries)) {
              <button mat-button (click)="saving.set(meal)">Save as a meal</button>
            }
          </section>
        }
      }
      @if (!d.entries.length) {
        <p>Nothing logged{{ isToday() ? ' yet today' : ' this day' }}. Tap “Ate it” in your inventory, or add food below.</p>
      }
    }

    @if (status()) {
      <p class="status" role="status">{{ status() }}</p>
    }
    <div class="add-head">
      <h2>Add food</h2>
      <a routerLink="/meals">All meals</a>
    </div>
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
    li { padding: 0.5rem 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    .entry { display: flex; align-items: center; justify-content: space-between; gap: 0.75rem; }
    small { display: block; color: var(--mat-sys-on-surface-variant); }
    .entry span { flex: 1; min-width: 0; }
    .edit { display: flex; flex-wrap: wrap; align-items: end; gap: 0.75rem; margin-top: 0.5rem; padding: 0.75rem;
            border-radius: 0.75rem; background: var(--mat-sys-surface-container); }
    .edit input { width: 6rem; }
    .edit p { flex-basis: 100%; margin: 0; }
    .edit-actions { display: flex; flex-wrap: wrap; gap: 0.25rem; flex-basis: 100%; }
    .danger { color: var(--mat-sys-error); }
    .add-head { display: flex; align-items: baseline; justify-content: space-between; margin-top: 1.5rem; }
    .add-head h2 { margin: 0; }
    .add-head a { font-weight: 600; }
    .status { color: var(--mat-sys-primary); font-weight: 600; }
    .star { flex: none; display: grid; place-items: center; width: 2.5rem; height: 2.5rem; padding: 0; border: 0; border-radius: 50%;
            background: none; color: var(--mat-sys-outline); cursor: pointer; }
    .star.on { color: var(--mat-sys-primary); --icon-fill: currentColor; }
    .save { display: flex; gap: 0.5rem; margin-top: 0.5rem; }
    .save input { flex: 1; min-width: 0; }
  `,
})
export class LogPage implements OnInit {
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
  protected readonly status = signal('');
  /** The entry being changed, and what it's being changed to. */
  protected readonly editing = signal<string | null>(null);
  protected readonly editQuantity = signal<number | null>(null);
  protected readonly editMeal = signal<MealType>('Lunch');
  protected readonly round = Math.round;
  protected readonly size = (e: FoodEntry) =>
    e.wholeMeal ? `${Math.round(e.quantity * 10) / 10} ${e.quantity === 1 ? 'portion' : 'portions'}` : formatQuantity(e.quantity, e.unit);
  /** A meal with one ingredient unknown still counts what is known, with a + for the rest. */
  protected readonly nutrition = ({ macros: m }: FoodEntry) =>
    m.incomplete && m.kcal === 0 ? 'nutrition unknown'
      : `${Math.round(m.kcal)} kcal, ${Math.round(m.proteinG)} g protein${m.incomplete ? '+' : ''}`;
  protected readonly unitName =(e: FoodEntry) => (e.unit === 'Pcs' ? 'pieces' : e.unit === 'Ml' ? 'ml' : 'g');
  /** Only foods logged one by one make a new meal; a meal that is already one doesn't need saving again. */
  protected readonly canSaveAsMeal = (entries: FoodEntry[]) => entries.some((e) => !e.wholeMeal);

  /** Opens at this day, from a link such as the stats. Today when not given or in the future. */
  readonly startDate = input<string | undefined>(undefined, { alias: 'date' });

  ngOnInit(): void {
    const start = this.startDate();
    if (start && /^\d{4}-\d\d-\d\d$/.test(start) && start < this.date()) this.date.set(start);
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
      this.editing.set(null);
      await this.load();
    } catch (err) {
      this.error.set(errorText(err));
    }
  }

  protected startEdit(e: FoodEntry): void {
    if (this.editing() === e.id) {
      this.editing.set(null);
      return;
    }
    this.editQuantity.set(e.quantity);
    this.editMeal.set(e.mealType);
    this.editing.set(e.id);
  }

  protected async saveEdit(e: FoodEntry): Promise<void> {
    const quantity = this.editQuantity();
    if (!quantity || quantity <= 0) return;
    this.error.set('');
    try {
      await this.api.editEntry(e.id, {
        ...(quantity !== e.quantity && !e.fromInventory ? { quantity } : {}),
        mealType: this.editMeal(),
      });
      this.editing.set(null);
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

  /** What you had at this meal becomes a meal everyone can use, and one of your favorites. */
  protected async saveAsMeal(meal: MealType): Promise<void> {
    this.error.set('');
    try {
      const saved = await this.api.mealFromDay(this.templateName().trim(), this.date(), meal);
      this.saving.set(null);
      this.templateName.set('');
      this.status.set(`Saved ${saved.name} as a meal. It's in your favorites, and everyone can find it under Meals.`);
      await this.quickLog()?.reloadFavorites();
    } catch (err) {
      this.error.set(errorText(err));
    }
  }
}
