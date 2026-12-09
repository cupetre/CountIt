import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Api, errorText, Macros, Meal, MealType, Product, Unit } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';

interface Row {
  name: string;
  quantity: number | null;
  unit: Unit;
  /** Picked from the food list. */
  product: Product | null;
  productId: string | null;
  /** The nutrition last saved, for this amount and unit. */
  saved: { macros: Macros; quantity: number; unit: Unit } | null;
}

const emptyRow = (): Row => ({ name: '', quantity: null, unit: 'G', product: null, productId: null, saved: null });

/**
 * A meal as its main ingredients, for one portion: name and amount is enough. Picking a food from the list gives its
 * nutrition; a plain name such as "rice" is looked up when saving.
 */
@Component({
  selector: 'app-meal-form-page',
  imports: [FormsModule, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" [routerLink]="backTo()"><app-icon name="back" /> {{ date() ? 'Log' : 'Meals' }}</a>
    <h1>{{ id() ? 'Edit meal' : 'New meal' }}</h1>
    @if (loaded()) {
      <form (ngSubmit)="save()">
        <label class="field">
          Name
          <input type="text" name="name" maxlength="100" autocomplete="off" placeholder="Chicken curry with rice" [(ngModel)]="name" />
        </label>
        <label class="field">
          Name in English <small class="muted">(optional, for anyone who doesn't read Slovenian)</small>
          <input type="text" name="englishName" maxlength="100" autocomplete="off" placeholder="Chicken curry with rice" [(ngModel)]="englishName" />
        </label>
        <label class="field">
          Where it's from <small class="muted">(optional)</small>
          <input type="text" name="place" maxlength="100" autocomplete="off" placeholder="A restaurant, such as Pizzeria Atrij, Koper" [(ngModel)]="place" />
        </label>

        <fieldset>
          <legend>Ingredients for one portion</legend>
          <ol>
            @for (r of rows(); track $index; let i = $index) {
              <li>
                <div class="row">
                  <input type="text" class="what" [name]="'what' + i" maxlength="100" autocomplete="off" placeholder="Chicken breast"
                         [attr.aria-label]="'Ingredient ' + (i + 1)" [ngModel]="r.name" (ngModelChange)="typed(i, $event)" />
                  <input type="number" class="amount" [name]="'amount' + i" min="0.1" step="any" inputmode="decimal" placeholder="300"
                         [attr.aria-label]="'Amount of ingredient ' + (i + 1)" [ngModel]="r.quantity" (ngModelChange)="change(i, { quantity: $event })"
                         (focus)="suggestingFor.set(null)" />
                  <select [name]="'unit' + i" [attr.aria-label]="'Unit of ingredient ' + (i + 1)" [ngModel]="r.unit"
                          (ngModelChange)="change(i, { unit: $event })">
                    @for (u of units; track u[0]) {
                      <option [value]="u[0]">{{ u[1] }}</option>
                    }
                  </select>
                  <button type="button" class="remove" [attr.aria-label]="'Remove ingredient ' + (i + 1)" (click)="removeRow(i)"
                          [disabled]="rows().length === 1"><app-icon name="close" /></button>
                </div>
                @if (suggestingFor() === i && suggestions().length) {
                  <ul class="suggestions" aria-label="Matching foods">
                    @for (p of suggestions(); track p.id) {
                      <li><button type="button" (click)="pick(i, p)">{{ p.name }}<small>{{ p.brand ?? p.localName ?? '' }}{{ per100(p) }}</small></button></li>
                    }
                  </ul>
                }
                <small class="note">{{ rowNote(r) }}</small>
              </li>
            }
          </ol>
          <button mat-stroked-button type="button" (click)="addRow()" [disabled]="rows().length >= 30">Add ingredient</button>
        </fieldset>

        <p class="total">{{ totalText() }}</p>
        @if (meal(); as m) {
          @if (m.place) {
            <p class="muted small">Amounts guessed from the {{ m.place }} menu. Change them if your portion was different.</p>
          }
          @if (m.addedBy) {
            <p class="muted small">Added by {{ m.addedBy }}{{ m.editedBy ? ', last changed by ' + m.editedBy : '' }}. Only you see this.</p>
          }
        }
        @if (error()) {
          <p class="error" role="alert">{{ error() }}</p>
        }
        <div class="actions">
          <button mat-flat-button [disabled]="!canSave() || busy()">{{ mealType() ? 'Save and add to ' + mealType()!.toLowerCase() : 'Save meal' }}</button>
          @if (meal()?.canDelete) {
            @if (confirming()) {
              <span class="confirm">
                Delete it for everyone?
                <button mat-button type="button" (click)="confirming.set(false)">Keep</button>
                <button mat-button type="button" class="danger" (click)="remove()">Delete</button>
              </span>
            } @else {
              <button mat-button type="button" (click)="confirming.set(true)">Delete meal</button>
            }
          }
        </div>
      </form>
    }
  `,
  styles: `
    form { display: grid; gap: 1.25rem; margin-top: 1rem; }
    [name='name'], [name='englishName'], [name='place'] { width: 100%; }
    .field:has([name='name']), .field:has([name='englishName']), .field:has([name='place']) { justify-items: stretch; }
    fieldset { display: grid; gap: 0.75rem; }
    ol { display: grid; gap: 0.75rem; margin: 0; padding: 0; list-style: none; }
    .row { display: flex; align-items: center; gap: 0.375rem; }
    /* No width of its own, so it takes what's left after the amount and unit. */
    .what { flex: 1; width: 0; min-width: 0; }
    .amount { flex: none; width: 4.25rem; }
    select { flex: none; width: 5.5rem; }
    .remove { flex: none; display: grid; place-items: center; width: 2.25rem; height: 2.25rem; padding: 0; border: 0;
              border-radius: 50%; background: none; color: var(--mat-sys-on-surface-variant); cursor: pointer; }
    .remove:disabled { visibility: hidden; }
    .note { display: block; margin-top: 0.25rem; color: var(--mat-sys-on-surface-variant); }
    .suggestions { list-style: none; margin: 0.25rem 0 0; padding: 0; border-radius: 0.5rem; background: var(--mat-sys-surface-container); }
    .suggestions button { width: 100%; padding: 0.625rem 0.75rem; border: 0; background: none; color: inherit; font: inherit;
                          text-align: left; cursor: pointer; }
    .suggestions small { display: block; color: var(--mat-sys-on-surface-variant); }
    .total { margin: 0; padding: 0.75rem 1rem; border-radius: 0.75rem; background: var(--mat-sys-surface-container); font-weight: 600; }
    .small { font-size: 0.875rem; margin: -0.75rem 0 0; }
    .actions { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem; }
    .confirm { display: flex; align-items: center; gap: 0.25rem; }
    .danger { color: var(--mat-sys-error); }
  `,
})
export class MealFormPage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);

  /** Editing this meal. A new one without. */
  readonly id = input<string>();
  /** Coming from the log: after saving, the meal is added to that day and meal. */
  readonly date = input<string>();
  readonly mealType = input<MealType>();
  /** What was searched for, as the name to start with. */
  readonly startName = input<string | undefined>(undefined, { alias: 'name' });

  protected readonly units: [Unit, string][] = [['G', 'g'], ['Ml', 'ml'], ['Pcs', 'pcs']];
  protected readonly meal = signal<Meal | null>(null);
  protected readonly loaded = signal(false);
  protected readonly name = signal('');
  protected readonly place = signal('');
  protected readonly englishName = signal('');
  protected readonly rows = signal<Row[]>([emptyRow(), emptyRow()]);
  protected readonly suggestions = signal<Product[]>([]);
  protected readonly suggestingFor = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly confirming = signal(false);
  protected readonly error = signal('');
  private timer?: ReturnType<typeof setTimeout>;

  protected readonly backTo = computed(() => (this.date() ? '/log' : '/meals'));
  protected readonly filled = computed(() => this.rows().filter((r) => r.name.trim() && (r.quantity ?? 0) > 0));
  protected readonly canSave = computed(() => this.name().trim() !== '' && this.filled().length > 0);
  protected readonly totalText = computed(() => {
    const rows = this.filled();
    if (!rows.length) return 'Add the main ingredients with their amounts. Small things like spices can be left out.';
    const known = rows.map((r) => this.macros(r));
    const sum = (key: 'kcal' | 'proteinG' | 'carbsG' | 'fatG') => Math.round(known.reduce((s, m) => s + (m?.[key] ?? 0), 0));
    const unknown = known.filter((m) => !m || m.incomplete).length;
    const text = `One portion: ${sum('kcal')} kcal · ${sum('proteinG')} g protein · ${sum('carbsG')} g carbs · ${sum('fatG')} g fat`;
    return unknown ? `${text}, plus ${unknown} ${unknown === 1 ? 'ingredient' : 'ingredients'} without nutrition yet` : text;
  });

  async ngOnInit(): Promise<void> {
    const id = this.id();
    if (!id) {
      this.name.set(this.startName() ?? '');
      this.loaded.set(true);
      return;
    }
    try {
      const meal = await this.api.meal(id);
      this.meal.set(meal);
      this.name.set(meal.name);
      this.place.set(meal.place ?? '');
      this.englishName.set(meal.englishName ?? '');
      this.rows.set(meal.ingredients.map((i) => ({
        name: i.name, quantity: i.quantity, unit: i.unit, product: null, productId: i.productId,
        saved: { macros: i.macros, quantity: i.quantity, unit: i.unit },
      })));
      this.loaded.set(true);
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected per100(p: Product): string {
    return p.per100 ? ` · ${Math.round(p.per100.kcal)} kcal per 100 g` : '';
  }

  protected rowNote(r: Row): string {
    if (!r.name.trim() || !((r.quantity ?? 0) > 0)) return '';
    const m = this.macros(r);
    if (!m) return r.productId ? 'Worked out when you save' : 'Pick a food from the list for its nutrition, or it is looked up when you save';
    if (m.incomplete) return 'Nutrition unknown';
    return `${Math.round(m.kcal)} kcal · ${Math.round(m.proteinG)} g protein`;
  }

  protected typed(i: number, name: string): void {
    // Another name means another food: the nutrition of the old one no longer applies.
    this.change(i, { name, product: null, productId: null, saved: null });
    clearTimeout(this.timer);
    this.suggestingFor.set(i);
    if (name.trim().length < 2) this.suggestions.set([]);
    else this.timer = setTimeout(() => void this.suggest(i, name), 200);
  }

  protected pick(i: number, p: Product): void {
    this.change(i, { name: p.name, product: p, productId: p.id, saved: null });
    this.suggestions.set([]);
    this.suggestingFor.set(null);
  }

  protected change(i: number, patch: Partial<Row>): void {
    this.rows.update((rows) => rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  }

  protected addRow(): void {
    this.rows.update((rows) => [...rows, emptyRow()]);
  }

  protected removeRow(i: number): void {
    this.rows.update((rows) => rows.filter((_, j) => j !== i));
    this.suggestingFor.set(null);
  }

  protected async save(): Promise<void> {
    if (!this.canSave()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const meal = await this.api.saveMeal(this.id(), {
        name: this.name().trim(),
        place: this.place().trim() || null,
        englishName: this.englishName().trim() || null,
        ingredients: this.filled().map((r) => ({ productId: r.productId, name: r.name.trim(), quantity: r.quantity!, unit: r.unit })),
      });
      const date = this.date();
      const mealType = this.mealType();
      if (date && mealType) {
        await this.api.logMeal(meal.id, date, mealType);
        await this.router.navigateByUrl('/log');
      } else {
        await this.router.navigateByUrl('/meals');
      }
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(): Promise<void> {
    try {
      await this.api.deleteMeal(this.id()!);
      await this.router.navigateByUrl(this.backTo());
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  /** What the row adds up to, while it can be worked out here. Null when only saving can tell. */
  private macros(r: Row): Macros | null {
    const q = r.quantity ?? 0;
    if (q <= 0) return null;
    if (r.product) {
      const n = r.product.per100;
      if (!n) return { kcal: 0, proteinG: 0, carbsG: 0, fatG: 0, incomplete: true };
      const grams = r.unit === 'Pcs' ? (r.product.gramsPerPiece ? q * r.product.gramsPerPiece : null) : q;
      if (grams === null) return { kcal: 0, proteinG: 0, carbsG: 0, fatG: 0, incomplete: true };
      const f = grams / 100;
      return { kcal: n.kcal * f, proteinG: n.proteinG * f, carbsG: n.carbsG * f, fatG: n.fatG * f, incomplete: false };
    }
    if (r.saved && r.saved.unit === r.unit && r.saved.quantity > 0) {
      const f = q / r.saved.quantity;
      const m = r.saved.macros;
      return { kcal: m.kcal * f, proteinG: m.proteinG * f, carbsG: m.carbsG * f, fatG: m.fatG * f, incomplete: m.incomplete };
    }
    return null;
  }

  private async suggest(i: number, name: string): Promise<void> {
    const found = await this.api.suggestProducts(name).catch(() => []);
    // Slow answers for what was typed before are dropped.
    if (this.suggestingFor() === i && this.rows()[i]?.name === name) this.suggestions.set(found.slice(0, 5));
  }
}
