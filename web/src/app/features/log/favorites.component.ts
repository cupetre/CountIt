import { Component, computed, inject, input, OnInit, output, signal } from '@angular/core';
import { Api, errorText, Favorite, FavoriteKind, mealNow, MealType } from '../../core/api/api';
import { formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';

type Filter = 'All' | FavoriteKind;

/** Meals and foods you have often. The + adds one to the day, taken from your pantry when you have it. */
@Component({
  selector: 'app-favorites',
  imports: [IconComponent],
  template: `
    <div class="head">
      <h2>Favorites</h2>
      @if (all().length) {
        <button type="button" class="link" (click)="editing.set(!editing())">{{ editing() ? 'Done' : 'Edit' }}</button>
      }
    </div>
    @if (all().length) {
      <div class="choices" role="group" aria-label="Show favorites">
        @for (f of filters; track f[0]) {
          <button type="button" [attr.aria-pressed]="filter() === f[0]" (click)="filter.set(f[0])">{{ f[1] }}</button>
        }
      </div>
      <ul>
        @for (f of shown(); track f.id) {
          <li>
            <span class="name">
              {{ f.name }}
              <small>{{ about(f) }}</small>
              <small>{{ macros(f) }}</small>
            </span>
            @if (editing()) {
              <button type="button" class="round" [attr.aria-label]="'Remove ' + f.name + ' from favorites'" (click)="remove(f)">
                <app-icon name="close" />
              </button>
            } @else {
              <button type="button" class="round add" [disabled]="busy()" [attr.aria-label]="'Add ' + f.name" (click)="add(f)">
                <app-icon name="plus" />
              </button>
            }
          </li>
        } @empty {
          <li class="none muted">No {{ filter() === 'Meal' ? 'meals' : 'foods' }} saved yet.</li>
        }
      </ul>
    } @else if (loaded()) {
      <p class="muted">Tap the star on a food in your log or pantry, or save a meal from the log. It shows up here, ready to add with one tap.</p>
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
    .head { display: flex; align-items: baseline; justify-content: space-between; }
    h2 { margin: 0; }
    .link { padding: 0.25rem; border: 0; background: none; color: var(--mat-sys-primary); font: inherit; font-weight: 600; cursor: pointer; }
    ul { display: flex; gap: 0.625rem; margin: 0; padding: 0 0 0.25rem; list-style: none; overflow-x: auto;
         scroll-snap-type: x proximity; }
    li { flex: none; display: flex; flex-direction: column; justify-content: space-between; gap: 0.5rem; width: 9.5rem;
         padding: 0.75rem; border-radius: 0.875rem; background: var(--mat-sys-surface-container); scroll-snap-align: start; }
    li.none { width: auto; background: none; padding: 0.25rem 0; }
    .name { font-weight: 600; line-height: 1.25; overflow-wrap: anywhere; }
    small { display: block; margin-top: 0.125rem; font-weight: 400; color: var(--mat-sys-on-surface-variant); }
    .round { align-self: flex-end; display: grid; place-items: center; width: 2.5rem; height: 2.5rem; padding: 0; border: 0;
             border-radius: 50%; background: var(--mat-sys-surface-container-highest); color: inherit; cursor: pointer; }
    .round.add { background: var(--mat-sys-primary); color: var(--mat-sys-on-primary); }
    .round:disabled { opacity: 0.5; cursor: default; }
    p { margin: 0; }
    .status { color: var(--mat-sys-primary); font-weight: 600; }
  `,
})
export class FavoritesComponent implements OnInit {
  private readonly api = inject(Api);
  readonly date = input.required<string>();
  /** The meal to add to. Without one, the meal of this hour. */
  readonly meal = input<MealType | null>(null);
  readonly logged = output<void>();

  protected readonly filters: [Filter, string][] = [['All', 'All'], ['Meal', 'Meals'], ['Food', 'Foods']];
  protected readonly filter = signal<Filter>('All');
  protected readonly all = signal<Favorite[]>([]);
  protected readonly loaded = signal(false);
  protected readonly editing = signal(false);
  protected readonly busy = signal(false);
  protected readonly status = signal('');
  protected readonly error = signal('');
  protected readonly shown = computed(() => this.all().filter((f) => this.filter() === 'All' || f.kind === this.filter()));

  ngOnInit(): void {
    void this.reload();
  }

  async reload(): Promise<void> {
    try {
      this.all.set(await this.api.favorites());
      this.loaded.set(true);
      if (!this.all().length) this.editing.set(false);
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected about(f: Favorite): string {
    if (f.kind === 'Meal') return `Meal · ${f.items.length} ${f.items.length === 1 ? 'food' : 'foods'}`;
    const [only] = f.items;
    return only ? formatQuantity(only.quantity, only.unit) : '';
  }

  protected macros(f: Favorite): string {
    const m = f.macros;
    if (m.incomplete && m.kcal === 0) return 'Nutrition unknown';
    return `${Math.round(m.kcal)} kcal · ${Math.round(m.proteinG)} g protein${m.incomplete ? '+' : ''}`;
  }

  protected async add(f: Favorite): Promise<void> {
    const meal = this.meal() ?? mealNow();
    await this.run(async () => {
      await this.api.logFavorite(f.id, this.date(), meal);
      this.status.set(`Added ${f.name} to ${meal.toLowerCase()}.`);
      this.logged.emit();
    });
  }

  protected async remove(f: Favorite): Promise<void> {
    await this.run(async () => {
      await this.api.removeFavorite(f.id);
      await this.reload();
    });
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
