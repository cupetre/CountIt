import { Component, computed, ElementRef, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, FoodCategory, LOCATIONS, NewFood, StorageLocation, Unit } from '../../core/api/api';
import { formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';

const KINDS: [FoodCategory, string][] = [
  ['Meat', 'Meat'], ['Poultry', 'Chicken and turkey'], ['Fish', 'Fish'], ['Dairy', 'Milk and yogurt'], ['Cheese', 'Cheese'],
  ['Eggs', 'Eggs'], ['Bread', 'Bread'], ['Fruit', 'Fruit'], ['LeafyVeg', 'Leafy vegetables'], ['OtherVeg', 'Other vegetables'],
  ['DryGoods', 'Rice, pasta and flour'], ['Canned', 'Canned food'], ['FrozenFood', 'Frozen food'], ['Snacks', 'Snacks'],
  ['Drinks', 'Drinks'], ['Condiments', 'Sauces and spreads'], ['Leftovers', 'Leftovers'], ['Other', 'Something else'],
];

/** Only the name and amount are required. Stays open, so you can add one food after another. */
@Component({
  selector: 'app-add-food-page',
  imports: [FormsModule, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/inventory"><app-icon name="back" /> Inventory</a>
    <h1>Add food</h1>
    <form (ngSubmit)="add()">
      <label class="field">
        What is it?
        <input #first type="text" name="name" maxlength="200" autocomplete="off" required [(ngModel)]="name" />
      </label>
      <div class="amount">
        <label class="field">
          How much?
          <input type="number" name="quantity" min="0.1" step="any" inputmode="decimal" required [(ngModel)]="quantity" />
        </label>
        <div class="choices" role="group" aria-label="Unit">
          @for (u of units; track u[0]) {
            <button type="button" [attr.aria-pressed]="unit() === u[0]" (click)="unit.set(u[0])">{{ u[1] }}</button>
          }
        </div>
      </div>

      <details>
        <summary>More details (optional)</summary>
        <div class="more">
          <label class="field">
            Kind of food
            <select name="category" [(ngModel)]="category">
              <option value="">Not set</option>
              @for (k of kinds; track k[0]) {
                <option [value]="k[0]">{{ k[1] }}</option>
              }
            </select>
            <small>Used to guess how long it keeps.</small>
          </label>
          <label class="field">
            Best before
            <input type="date" name="labelExpiry" [(ngModel)]="labelExpiry" />
          </label>
          <fieldset>
            <legend>Where does it go?</legend>
            <div class="choices">
              @for (l of locations; track l) {
                <button type="button" [attr.aria-pressed]="location() === l"
                        (click)="location.set(location() === l ? null : l)">{{ l }}</button>
              }
            </div>
          </fieldset>
          <label class="field">
            Price (€)
            <input type="number" name="price" min="0" step="any" inputmode="decimal" [(ngModel)]="price" />
          </label>
          @if (unit() === 'Pcs') {
            <label class="field">
              Weight of one piece (g)
              <input type="number" name="gramsPerPiece" min="0.1" step="any" inputmode="decimal" [(ngModel)]="gramsPerPiece" />
            </label>
          }
          <fieldset>
            <legend>Nutrition per 100 {{ unit() === 'Ml' ? 'ml' : 'g' }}</legend>
            <div class="nutrition">
              <label class="field">Calories (kcal)
                <input type="number" name="kcal" min="0" step="any" inputmode="decimal" [(ngModel)]="kcal" /></label>
              <label class="field">Protein (g)
                <input type="number" name="protein" min="0" step="any" inputmode="decimal" [(ngModel)]="protein" /></label>
              <label class="field">Carbs (g)
                <input type="number" name="carbs" min="0" step="any" inputmode="decimal" [(ngModel)]="carbs" /></label>
              <label class="field">Fat (g)
                <input type="number" name="fat" min="0" step="any" inputmode="decimal" [(ngModel)]="fat" /></label>
            </div>
          </fieldset>
        </div>
      </details>

      @if (error()) {
        <p class="error" role="alert">{{ error() }}</p>
      }
      <button mat-flat-button [disabled]="!canAdd() || busy()">Add food</button>
      <p class="added" role="status">{{ added() }}</p>
    </form>
  `,
  styles: `
    form, .more { display: grid; gap: 1.25rem; }
    form { margin-top: 1rem; }
    .more { padding-top: 1rem; }
    .amount { display: flex; flex-wrap: wrap; align-items: end; gap: 0.75rem; }
    .amount input { width: 8rem; }
    [name='name'] { width: 100%; }
    .field:has([name='name']) { justify-items: stretch; }
    summary { padding: 0.5rem 0; cursor: pointer; color: var(--mat-sys-primary); font-weight: 600; }
    .nutrition { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .nutrition input { width: 100%; }
    .added { min-height: 1.5rem; margin: 0; }
  `,
})
export class AddFoodPage {
  private readonly api = inject(Api);
  private readonly first = viewChild.required<ElementRef<HTMLInputElement>>('first');

  protected readonly units: [Unit, string][] = [['G', 'g'], ['Ml', 'ml'], ['Pcs', 'pieces']];
  protected readonly locations = LOCATIONS;
  protected readonly kinds = KINDS;

  protected readonly name = signal('');
  protected readonly quantity = signal<number | null>(null);
  protected readonly unit = signal<Unit>('G');
  protected readonly category = signal<FoodCategory | ''>('');
  protected readonly labelExpiry = signal('');
  protected readonly location = signal<StorageLocation | null>(null);
  protected readonly price = signal<number | null>(null);
  protected readonly gramsPerPiece = signal<number | null>(null);
  protected readonly kcal = signal<number | null>(null);
  protected readonly protein = signal<number | null>(null);
  protected readonly carbs = signal<number | null>(null);
  protected readonly fat = signal<number | null>(null);

  protected readonly canAdd = computed(() => this.name().trim() !== '' && (this.quantity() ?? 0) > 0);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly added = signal('');

  protected async add(): Promise<void> {
    if (!this.canAdd()) return;
    const nutrition = [this.kcal(), this.protein(), this.carbs(), this.fat()];
    const filled = nutrition.filter((n) => n !== null);
    if (filled.length > 0 && filled.length < 4) {
      this.error.set('Fill in all four nutrition values, or leave them all empty.');
      return;
    }

    const food: NewFood = { name: this.name().trim(), quantity: this.quantity(), unit: this.unit() };
    if (this.category()) food.category = this.category() as FoodCategory;
    if (this.labelExpiry()) food.labelExpiry = this.labelExpiry();
    if (this.location()) food.location = this.location();
    if (this.price() !== null) food.price = this.price();
    if (this.unit() === 'Pcs' && this.gramsPerPiece() !== null) food.gramsPerPiece = this.gramsPerPiece();
    if (filled.length === 4) {
      const [kcal, proteinG, carbsG, fatG] = filled;
      food.per100 = { kcal, proteinG, carbsG, fatG, fiberG: null, sugarG: null, saltG: null };
    }

    this.busy.set(true);
    this.error.set('');
    this.added.set('');
    try {
      await this.api.addFood(food);
      this.added.set(`Added ${food.name}, ${formatQuantity(this.quantity()!, this.unit())}. Add another, or go back.`);
      this.clear();
      this.first().nativeElement.focus();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }

  private clear(): void {
    for (const text of [this.name, this.labelExpiry]) text.set('');
    for (const n of [this.quantity, this.price, this.gramsPerPiece, this.kcal, this.protein, this.carbs, this.fat]) n.set(null);
    this.category.set('');
    this.location.set(null);
    this.unit.set('G');
  }
}
