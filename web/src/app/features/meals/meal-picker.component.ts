import { Component, computed, inject, input, OnDestroy, OnInit, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api, errorText, Meal, mealNow, MealPlace, MealType } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';

/** Search everyone's meals and add one to the day with the +. The star keeps it in your favorites. */
@Component({
  selector: 'app-meal-picker',
  imports: [FormsModule, IconComponent, RouterLink],
  template: `
    <div class="search">
      <input type="search" name="mealSearch" placeholder="Search, such as curry" aria-label="Search meals"
             autocomplete="off" [(ngModel)]="query" (ngModelChange)="typed()" />
      <a class="new" routerLink="/meals/new" [queryParams]="{ date: date(), mealType: mealToAdd() }">Add a meal</a>
    </div>
    @if (browsing()) {
      <div class="choices filters" role="group" aria-label="Show meals">
        <button type="button" [attr.aria-pressed]="filter() === ''" (click)="show('')">All</button>
        <button type="button" [attr.aria-pressed]="filter() === protein" (click)="show(protein)">High protein</button>
        @for (p of places(); track p.place) {
          <button type="button" [attr.aria-pressed]="filter() === p.place" (click)="show(p.place)">{{ short(p.place) }}</button>
        }
      </div>
    }
    <div class="portions" role="group" aria-label="Portion">
      <span>Portion</span>
      @for (p of portionChoices; track p[0]) {
        <button type="button" [attr.aria-pressed]="portions() === p[0]" [attr.aria-label]="p[1] + ' portion'" (click)="portions.set(p[0])">{{ p[1] }}</button>
      }
    </div>
    @if (loaded()) {
      <ul>
        @for (m of shown(); track m.id) {
          <li>
            <a class="name" [routerLink]="['/meals', m.id]">
              {{ m.name }}
              @if (m.englishName) {
                <small class="en" lang="en">{{ m.englishName }}</small>
              }
              <small>{{ macros(m) }}</small>
              @if (m.place) {
                <small class="place">From {{ m.place }}</small>
              }
              <small>{{ about(m) }}</small>
            </a>
            <button type="button" class="star" [class.on]="m.favoriteId" [attr.aria-pressed]="!!m.favoriteId"
                    [attr.aria-label]="'Keep ' + m.name + ' in favorites'" (click)="star(m)"><app-icon name="star" /></button>
            <button type="button" class="round" [disabled]="busy()" [attr.aria-label]="'Add ' + m.name" (click)="add(m)">
              <app-icon name="plus" />
            </button>
          </li>
        } @empty {
          <li class="none muted">
            @if (filter()) {
              Nothing here{{ query().trim() ? ' with that name' : '' }}.
            } @else if (query().trim()) {
              No meal called that yet. <a routerLink="/meals/new" [queryParams]="{ date: date(), mealType: mealToAdd(), name: query().trim() }">Add it</a>, and everyone can use it.
            } @else {
              No meals yet. Add the first one, such as chicken curry with rice, and everyone can use it.
            }
          </li>
        }
      </ul>
      @if (more()) {
        <a class="all" routerLink="/meals">See all {{ meals().length }} meals</a>
      }
    }
    @if (status()) {
      <p class="status" role="status">{{ status() }}</p>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    :host { display: grid; gap: 0.75rem; }
    .search { display: flex; align-items: center; gap: 0.75rem; }
    .search input { flex: 1; width: 0; min-width: 0; }
    /* One row that scrolls sideways, so many places don't push the meals down. */
    .filters { flex-wrap: nowrap; overflow-x: auto; scrollbar-width: none; }
    .filters button { flex: none; }
    .portions { display: flex; align-items: center; gap: 0.25rem; font-size: 0.875rem; color: var(--mat-sys-on-surface-variant); }
    .portions span { margin-right: 0.25rem; }
    .portions button { min-width: 2.5rem; height: 2rem; padding: 0 0.5rem; border: 1px solid var(--mat-sys-outline-variant);
                       border-radius: 1rem; background: none; color: inherit; font: inherit; cursor: pointer; }
    .portions button[aria-pressed='true'] { background: var(--mat-sys-secondary-container); color: var(--mat-sys-on-secondary-container);
                                            border-color: transparent; font-weight: 600; }
    .en { font-style: italic; }
    .new, .all { font-weight: 600; white-space: nowrap; }
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; gap: 0.5rem; padding: 0.5rem 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    li.none { display: block; border: 0; }
    .name { flex: 1; min-width: 0; color: inherit; text-decoration: none; font-weight: 600; overflow-wrap: anywhere; }
    small { display: block; font-weight: 400; color: var(--mat-sys-on-surface-variant); }
    .star, .round { flex: none; display: grid; place-items: center; width: 2.5rem; height: 2.5rem; padding: 0; border: 0;
                    border-radius: 50%; cursor: pointer; }
    .star { background: none; color: var(--mat-sys-outline); }
    .star.on { color: var(--mat-sys-primary); --icon-fill: currentColor; }
    .round { background: var(--mat-sys-primary); color: var(--mat-sys-on-primary); }
    .round:disabled { opacity: 0.5; cursor: default; }
    p { margin: 0; }
    .status { color: var(--mat-sys-primary); font-weight: 600; }
  `,
})
export class MealPickerComponent implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  readonly date = input.required<string>();
  /** The meal to add to. Without one, the meal of this hour. */
  readonly meal = input<MealType | null>(null);
  /** How many to show. All of them when not set. */
  readonly limit = input<number | null>(null);
  readonly logged = output<void>();
  /** A meal was starred or unstarred, so the favorites bar is out of date. */
  readonly favoritesChanged = output<void>();

  protected readonly query = signal('');
  protected readonly protein = 'High protein';
  /** '' for all meals, the high-protein list, or one place's dishes. */
  protected readonly filter = signal('');
  protected readonly places = signal<MealPlace[]>([]);
  protected readonly portionChoices: [number, string][] = [[0.5, '½'], [1, '1'], [1.5, '1½'], [2, '2']];
  protected readonly portions = signal(1);
  protected readonly meals = signal<Meal[]>([]);
  protected readonly loaded = signal(false);
  protected readonly busy = signal(false);
  protected readonly status = signal('');
  protected readonly error = signal('');
  protected readonly mealToAdd = computed(() => this.meal() ?? mealNow());
  protected readonly shown = computed(() => (this.limit() ? this.meals().slice(0, this.limit()!) : this.meals()));
  protected readonly more = computed(() => this.shown().length < this.meals().length);
  /** The full list browses; the short one on Today only searches. */
  protected readonly browsing = computed(() => !this.limit());
  private timer?: ReturnType<typeof setTimeout>;

  ngOnInit(): void {
    void this.search();
    if (this.browsing()) this.api.mealPlaces().then((p) => this.places.set(p), () => undefined);
  }

  ngOnDestroy(): void {
    clearTimeout(this.timer);
  }

  protected typed(): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.search(), 250);
  }

  protected show(filter: string): void {
    this.filter.set(filter);
    void this.search();
  }

  /** "Pizzeria Atrij, Koper" is "Pizzeria Atrij" on its button. */
  protected short = (place: string) => place.split(',')[0];

  protected macros(m: Meal): string {
    if (m.macros.incomplete && m.macros.kcal === 0) return 'Nutrition unknown';
    return `${Math.round(m.macros.kcal)} kcal · ${Math.round(m.macros.proteinG)} g protein${m.macros.incomplete ? '+' : ''}`;
  }

  protected about(m: Meal): string {
    const parts = m.ingredients.slice(0, 3).map((i) => i.name.toLowerCase());
    const rest = m.ingredients.length - parts.length;
    return parts.join(', ') + (rest > 0 ? ` and ${rest} more` : '');
  }

  protected add = (m: Meal) =>
    this.run(async () => {
      const meal = this.mealToAdd();
      const portions = this.portions();
      await this.api.logMeal(m.id, this.date(), meal, portions);
      const amount = portions === 1 ? '' : `${this.portionChoices.find((p) => p[0] === portions)![1]} × `;
      this.status.set(`Added ${amount}${m.name} to ${meal.toLowerCase()}.`);
      this.logged.emit();
    });

  protected star = (m: Meal) =>
    this.run(async () => {
      await (m.favoriteId ? this.api.unfavoriteMeal(m.id) : this.api.favoriteMeal(m.id));
      // The id itself is only used to know that it's a favorite.
      this.meals.update((all) => all.map((x) => (x.id === m.id ? { ...x, favoriteId: m.favoriteId ? null : 'yes' } : x)));
      this.favoritesChanged.emit();
    });

  private async search(): Promise<void> {
    const query = this.query().trim();
    const filter = this.filter();
    try {
      const found = await this.api.meals(query, filter === this.protein ? { highProtein: true } : { place: filter || undefined });
      // Slow answers for what was typed or picked before are dropped.
      if (this.query().trim() !== query || this.filter() !== filter) return;
      this.meals.set(found);
      this.loaded.set(true);
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    this.status.set('');
    try {
      await action();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
