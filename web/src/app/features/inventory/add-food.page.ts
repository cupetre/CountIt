import { HttpErrorResponse } from '@angular/common/http';
import { booleanAttribute, Component, computed, ElementRef, inject, input, OnInit, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, FoodCategory, LOCATIONS, NewFood, Product, StorageLocation, Unit } from '../../core/api/api';
import { formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';
import { BarcodeScannerComponent } from './barcode-scanner.component';

const KINDS: [FoodCategory, string][] = [
  ['Meat', 'Meat'], ['Poultry', 'Chicken and turkey'], ['Fish', 'Fish'], ['Dairy', 'Milk and yogurt'], ['Cheese', 'Cheese'],
  ['Eggs', 'Eggs'], ['Bread', 'Bread'], ['Fruit', 'Fruit'], ['LeafyVeg', 'Leafy vegetables'], ['OtherVeg', 'Other vegetables'],
  ['DryGoods', 'Rice, pasta and flour'], ['Canned', 'Canned food'], ['FrozenFood', 'Frozen food'], ['Snacks', 'Snacks'],
  ['Drinks', 'Drinks'], ['Condiments', 'Sauces and spreads'], ['Leftovers', 'Leftovers'], ['Other', 'Something else'],
];

/** Only the name and amount are required. Stays open, so you can add one food after another. */
@Component({
  selector: 'app-add-food-page',
  imports: [BarcodeScannerComponent, FormsModule, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/inventory"><app-icon name="back" /> Inventory</a>
    <h1>Add food</h1>
    @if (scanning()) {
      <app-barcode-scanner (found)="lookUp($event)" />
      <button mat-button type="button" (click)="scanning.set(false)">Close camera</button>
    } @else {
      <button mat-stroked-button type="button" class="scan" (click)="scanning.set(true)">Scan barcode</button>
    }
    <form (ngSubmit)="add()">
      @if (hint()) {
        <p class="hint" role="status">{{ hint() }}</p>
      }
      <label class="field">
        What is it?
        <input #first type="text" name="name" maxlength="200" autocomplete="off" required [(ngModel)]="name"
               (ngModelChange)="typed($event)" />
      </label>
      @if (suggestions().length) {
        <ul class="suggestions" aria-label="Matching products">
          @for (p of suggestions(); track p.id) {
            <li>
              <button type="button" (click)="pick(p)">
                {{ p.name }}<small>{{ p.brand ?? p.localName }}{{ p.packAmount && p.packUnit ? ' · ' + size(p.packAmount, p.packUnit) : '' }}</small>
              </button>
            </li>
          }
        </ul>
      }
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

      @if (nutritionText()) {
        <p class="muted">{{ nutritionText() }}</p>
      }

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
    .scan { width: 100%; margin-top: 0.5rem; }
    .hint { margin: 0; padding: 0.75rem 1rem; border-radius: 0.5rem; background: var(--mat-sys-secondary-container); }
    .suggestions { list-style: none; margin: -0.75rem 0 0; padding: 0; border-radius: 0.5rem; background: var(--mat-sys-surface-container); }
    .suggestions button { width: 100%; padding: 0.625rem 0.75rem; border: 0; background: none; color: inherit; font: inherit;
                          text-align: left; cursor: pointer; }
    .suggestions small { display: block; color: var(--mat-sys-on-surface-variant); }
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
export class AddFoodPage implements OnInit {
  private readonly api = inject(Api);
  private readonly first = viewChild.required<ElementRef<HTMLInputElement>>('first');

  /** Opens the camera straight away. */
  readonly scan = input(false, { transform: booleanAttribute });
  protected readonly scanning = signal(false);
  protected readonly hint = signal('');
  protected readonly suggestions = signal<Product[]>([]);
  protected readonly size = formatQuantity;
  private product: Product | null = null;
  private barcode: string | null = null;
  private timer?: ReturnType<typeof setTimeout>;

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

  /** What the entered amount holds, or 100 g of it while the amount isn't known. */
  protected readonly nutritionText = computed(() => {
    const values = [this.kcal(), this.protein(), this.carbs(), this.fat()];
    if (values.some((v) => v === null)) return '';
    const quantity = this.quantity() ?? 0;
    const grams = this.unit() === 'Pcs' ? quantity * (this.gramsPerPiece() ?? 0) : quantity;
    const [kcal, protein, carbs, fat] = values.map((v) => Math.round((v! * (grams > 0 ? grams : 100)) / 100));
    const amount = grams > 0 ? formatQuantity(quantity, this.unit()) : `100 ${this.unit() === 'Ml' ? 'ml' : 'g'}`;
    return `${amount}: ${kcal} kcal · ${protein} g protein · ${carbs} g carbs · ${fat} g fat`;
  });

  protected readonly canAdd = computed(() => this.name().trim() !== '' && (this.quantity() ?? 0) > 0);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly added = signal('');

  ngOnInit(): void {
    this.scanning.set(this.scan());
  }

  protected async lookUp(code: string): Promise<void> {
    this.scanning.set(false);
    this.added.set('');
    this.clear();
    this.barcode = code;
    try {
      this.pick(await this.api.productByBarcode(code));
    } catch (e) {
      if (e instanceof HttpErrorResponse && e.status === 404) this.hint.set('New barcode. Type its name once, and Pantry remembers it.');
      else this.error.set(errorText(e));
    }
  }

  protected pick(product: Product): void {
    this.product = product;
    this.name.set(product.name);
    this.suggestions.set([]);
    this.showDetails(product);
    if (product.category === 'Other')
      this.hint.set("Pantry doesn't know what kind of food this is. Set it under More details for a better expiry guess.");
    if (product.packAmount && product.packUnit) {
      this.quantity.set(product.packAmount);
      this.unit.set(product.packUnit);
    }
  }

  protected typed(name: string): void {
    if (this.product) this.showDetails(null); // Another name means another food, with other nutrition.
    this.product = null;
    clearTimeout(this.timer);
    if (name.trim().length < 2) this.suggestions.set([]);
    else this.timer = setTimeout(() => void this.suggest(name), 200);
  }

  private showDetails(product: Product | null): void {
    const n = product?.per100;
    this.kcal.set(n?.kcal ?? null);
    this.protein.set(n?.proteinG ?? null);
    this.carbs.set(n?.carbsG ?? null);
    this.fat.set(n?.fatG ?? null);
    this.gramsPerPiece.set(product?.gramsPerPiece ?? null);
    this.category.set(product && product.category !== 'Other' ? (product.category ?? '') : '');
  }

  private async suggest(name: string): Promise<void> {
    const found = await this.api.suggestProducts(name).catch(() => []);
    // Slow answers for what was typed before are dropped.
    if (this.name() === name && !this.product) this.suggestions.set(found.slice(0, 5));
  }

  protected async add(): Promise<void> {
    if (!this.canAdd()) return;
    const nutrition = [this.kcal(), this.protein(), this.carbs(), this.fat()];
    const filled = nutrition.filter((n) => n !== null);
    if (filled.length > 0 && filled.length < 4) {
      this.error.set('Fill in all four nutrition values, or leave them all empty.');
      return;
    }

    const name = this.name().trim();
    const food: NewFood = { quantity: this.quantity(), unit: this.unit() };
    if (this.product) food.productId = this.product.id;
    else {
      food.name = name;
      if (this.barcode) food.barcode = this.barcode;
    }
    // Details that came with the picked food stay out, so it's used as it is. Only what you changed is sent.
    const known = this.product;
    const grams = this.gramsPerPiece();
    if (this.category() && this.category() !== known?.category) food.category = this.category() as FoodCategory;
    if (this.labelExpiry()) food.labelExpiry = this.labelExpiry();
    if (this.location()) food.location = this.location();
    if (this.price() !== null) food.price = this.price();
    if (this.unit() === 'Pcs' && grams !== null && grams !== known?.gramsPerPiece) food.gramsPerPiece = grams;
    if (filled.length === 4) {
      const [kcal, proteinG, carbsG, fatG] = filled;
      const n = known?.per100;
      if (n?.kcal !== kcal || n.proteinG !== proteinG || n.carbsG !== carbsG || n.fatG !== fatG)
        food.per100 = { fiberG: null, sugarG: null, saltG: null, ...n, kcal, proteinG, carbsG, fatG };
    }

    this.busy.set(true);
    this.error.set('');
    this.added.set('');
    try {
      await this.api.addFood(food);
      this.added.set(`Added ${name}, ${formatQuantity(this.quantity()!, this.unit())}. Add another, or go back.`);
      const scanned = this.barcode !== null;
      this.clear();
      if (!scanned) this.first().nativeElement.focus(); // After a scan, the keyboard would be in the way.
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }

  private clear(): void {
    clearTimeout(this.timer);
    this.product = this.barcode = null;
    this.suggestions.set([]);
    this.hint.set('');
    for (const text of [this.name, this.labelExpiry]) text.set('');
    for (const n of [this.quantity, this.price, this.gramsPerPiece, this.kcal, this.protein, this.carbs, this.fat]) n.set(null);
    this.category.set('');
    this.location.set(null);
    this.unit.set('G');
  }
}
