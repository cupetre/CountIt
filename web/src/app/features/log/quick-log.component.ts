import { Component, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, errorText, LogItem, MEALS, MealType, mealNow, PreviewItem } from '../../core/api/api';
import { formatQuantity } from '../../core/format';
import { MealPickerComponent } from '../meals/meal-picker.component';
import { FavoritesComponent } from './favorites.component';

interface Line extends PreviewItem {
  keep: boolean;
}

/** Type what you ate, check what Pantry understood, log it. Or add a favorite with one tap. */
@Component({
  selector: 'app-quick-log',
  imports: [FavoritesComponent, FormsModule, MatButtonModule, MealPickerComponent],
  template: `
    <label class="field">
      Meal
      <select name="mealType" [(ngModel)]="meal">
        @for (m of meals; track m) {
          <option [value]="m">{{ m }}</option>
        }
      </select>
    </label>

    <app-favorites [date]="date()" [meal]="meal()" (logged)="logged.emit()" />

    <section class="meals">
      <h2>Pick a meal</h2>
      <app-meal-picker [date]="date()" [meal]="meal()" [limit]="4" (logged)="logged.emit()" (favoritesChanged)="reloadFavorites()" />
    </section>

    <label class="field">
      What did you eat?
      <textarea name="meal" rows="2" placeholder="2 eggs, 150 g chicken breast, 1 banana" [(ngModel)]="text"></textarea>
    </label>
    <button mat-stroked-button type="button" [disabled]="!text().trim() || busy()" (click)="read()">Read</button>

    @if (lines().length) {
      <ul>
        @for (l of lines(); track $index) {
          <li [class.off]="!l.keep">
            <input type="checkbox" [(ngModel)]="l.keep" [name]="'keep' + $index" [attr.aria-label]="'Log ' + l.text" />
            <span>
              {{ l.foodName ?? l.text }}
              <small>{{ size(l) }}{{ l.inventoryItemId ? ' · from your inventory' : '' }} ·
                {{ l.macros.incomplete ? 'nutrition unknown' : round(l.macros.kcal) + ' kcal, ' + round(l.macros.proteinG) + ' g protein' }}</small>
            </span>
            <input type="number" min="0.1" step="any" class="amount" [name]="'q' + $index" [(ngModel)]="l.quantity"
                   [attr.aria-label]="'Amount of ' + l.text" />
          </li>
        }
      </ul>
      <p class="muted">{{ total() }}</p>
      <button mat-flat-button type="button" [disabled]="!kept().length || busy()" (click)="log()">
        Log {{ kept().length }} {{ kept().length === 1 ? 'food' : 'foods' }}
      </button>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    :host { display: grid; gap: 1rem; }
    .field:has(textarea) { justify-items: stretch; }
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; gap: 0.75rem; padding: 0.5rem 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    li.off span { opacity: 0.5; text-decoration: line-through; }
    li span { flex: 1; min-width: 0; }
    small { display: block; color: var(--mat-sys-on-surface-variant); }
    .amount { width: 5rem; }
    p { margin: 0; }
    .meals { display: grid; gap: 0.75rem; }
    .meals h2 { margin: 0; }
  `,
})
export class QuickLogComponent {
  private readonly api = inject(Api);
  private readonly favorites = viewChild(FavoritesComponent);
  readonly date = input.required<string>();
  readonly logged = output<void>();

  protected readonly meals = MEALS;
  protected readonly meal = signal<MealType>(mealNow());
  protected readonly text = signal('');
  protected readonly lines = signal<Line[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly kept = computed(() => this.lines().filter((l) => l.keep));
  protected readonly total = computed(() => {
    const kept = this.kept();
    const kcal = kept.reduce((s, l) => s + l.macros.kcal, 0);
    const protein = kept.reduce((s, l) => s + l.macros.proteinG, 0);
    return `${Math.round(kcal)} kcal, ${Math.round(protein)} g protein${kept.some((l) => l.macros.incomplete) ? ' or more' : ''}`;
  });
  protected readonly round = Math.round;
  protected readonly size = (l: Line) => formatQuantity(l.quantity, l.unit);

  /** After a favorite was saved somewhere else on the page. */
  async reloadFavorites(): Promise<void> {
    await this.favorites()?.reload();
  }

  protected read = () =>
    this.run(async () => this.lines.set((await this.api.previewFood(this.text())).map((p) => ({ ...p, keep: true }))));

  protected log = () =>
    this.run(async () => {
      const items: LogItem[] = this.kept().map((l) =>
        l.inventoryItemId ? { inventoryItemId: l.inventoryItemId, quantity: l.quantity }
        : l.productId ? { productId: l.productId, quantity: l.quantity, unit: l.unit }
        : { name: l.text, quantity: l.quantity, unit: l.unit },
      );
      await this.api.logFood(this.date(), this.meal(), items);
      this.text.set('');
      this.lines.set([]);
      this.logged.emit();
    });

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await action();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
