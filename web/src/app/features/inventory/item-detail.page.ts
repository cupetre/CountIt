import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, input, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { Api, ConsumeResult, ConsumptionKind, errorText, FoodCategory, InventoryDetail, ItemEdit, LOCATIONS } from '../../core/api/api';
import { KINDS } from '../../core/kinds';
import { Undo } from '../../core/undo';

interface FoodForm {
  name: string;
  category: FoodCategory;
  kcal: number | null;
  protein: number | null;
  carbs: number | null;
  fat: number | null;
}
import { formatDaysLeft, formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';
import { ConsumeSheetComponent } from './consume-sheet.component';

@Component({
  selector: 'app-item-detail-page',
  imports: [ConsumeSheetComponent, DatePipe, DecimalPipe, FormsModule, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/inventory"><app-icon name="back" /> Inventory</a>
    @if (detail(); as d) {
      <h1>{{ d.item.name }}</h1>
      <p class="muted">{{ d.item.brand }}</p>
      <p class="left">
        <strong>{{ quantity(d.item.quantityLeft, d.item.unit) }}</strong> left ·
        {{ days(d.item.daysLeft) }} ({{ d.item.expiresOn | date: 'd MMM y' }},
        {{ d.item.expirySource === 'Label' ? 'from the label' : 'estimate' }})
      </p>

      @if (d.item.status === 'Active') {
        <div class="actions">
          <button mat-flat-button (click)="using.set('Eaten')">Ate it</button>
          <button mat-stroked-button (click)="using.set('Wasted')">Threw it out</button>
          @if (!d.item.opened) {
            <button mat-stroked-button (click)="edit({ opened: true })">Opened it</button>
          }
        </div>
        <h2>Where it is</h2>
        <div class="choices" role="group" aria-label="Where it is">
          @for (l of locations; track l) {
            <button type="button" [attr.aria-pressed]="d.item.location === l" (click)="edit({ location: l })">{{ l }}</button>
          }
        </div>
        <label class="field">
          Date on the label
          <input #label type="date" [value]="d.item.expirySource === 'Label' ? d.item.expiresOn : ''"
                 (change)="label.value && edit({ labelExpiry: label.value })" />
        </label>
      }

      <h2>Nutrition</h2>
      @if (d.product.per100; as n) {
        <table>
          <thead><tr><td></td><th scope="col">Per 100</th><th scope="col">Whole pack</th></tr></thead>
          <tbody>
            <tr><th scope="row">Energy</th><td>{{ n.kcal | number: '1.0-0' }} kcal</td>
                <td>{{ pack(d, d.perPack.kcal, 'kcal') }}</td></tr>
            <tr><th scope="row">Protein</th><td>{{ n.proteinG | number: '1.0-1' }} g</td>
                <td>{{ pack(d, d.perPack.proteinG, 'g') }}</td></tr>
            <tr><th scope="row">Carbs</th><td>{{ n.carbsG | number: '1.0-1' }} g</td>
                <td>{{ pack(d, d.perPack.carbsG, 'g') }}</td></tr>
            <tr><th scope="row">Fat</th><td>{{ n.fatG | number: '1.0-1' }} g</td>
                <td>{{ pack(d, d.perPack.fatG, 'g') }}</td></tr>
          </tbody>
        </table>
      } @else {
        <p>Not known yet. You can fill it in the next time you add this food.</p>
      }
      <dl>
        <div><dt>Protein per 100 kcal</dt><dd>{{ d.item.proteinPer100Kcal ?? '–' }} g</dd></div>
        <div><dt>Protein per euro</dt><dd>{{ d.proteinPerEuro ?? '–' }} g</dd></div>
        <div><dt>Nutri-Score</dt><dd>{{ d.product.nutriScore ?? '–' }}</dd></div>
        <div><dt>Processing (NOVA 1–4)</dt><dd>{{ d.product.nova ?? '–' }}</dd></div>
      </dl>
      @if (d.product.source === 'Estimate' && d.product.per100) {
        <p class="muted">Nutrition is an estimate. This product wasn't in the food databases.</p>
      }
      @if (d.foodAddedBy || d.foodEditedBy) {
        <p class="muted" data-only-owner>
          {{ d.foodAddedBy ? 'Added to the food list by ' + d.foodAddedBy : 'From the food databases' }}{{ d.foodEditedBy ? ', last changed by ' + d.foodEditedBy : '' }}.
          Only you see this.
        </p>
      }

      @if (food(); as f) {
        <form class="food" (ngSubmit)="saveFood(d)">
          <p class="muted">Everyone using this app shares the food list, so your correction helps them too.</p>
          <label class="field">Name <input type="text" name="foodName" maxlength="200" required [(ngModel)]="f.name" /></label>
          <label class="field">Kind of food
            <select name="foodKind" [(ngModel)]="f.category">
              @for (k of kinds; track k[0]) {
                <option [value]="k[0]">{{ k[1] }}</option>
              }
            </select>
          </label>
          <div class="nutrition">
            <label class="field">Calories (kcal) <input type="number" name="kcal" min="0" step="any" [(ngModel)]="f.kcal" /></label>
            <label class="field">Protein (g) <input type="number" name="protein" min="0" step="any" [(ngModel)]="f.protein" /></label>
            <label class="field">Carbs (g) <input type="number" name="carbs" min="0" step="any" [(ngModel)]="f.carbs" /></label>
            <label class="field">Fat (g) <input type="number" name="fat" min="0" step="any" [(ngModel)]="f.fat" /></label>
          </div>
          <p class="muted">Per 100 g. Your changes are only for you.</p>
          <div class="actions">
            <button mat-flat-button [disabled]="!f.name.trim()">Save</button>
            <button mat-button type="button" (click)="food.set(null)">Cancel</button>
          </div>
        </form>
      } @else {
        <button mat-button class="correct" (click)="startEditing(d)">Correct this food</button>
      }

      <button type="button" class="favorite" [class.on]="d.favoriteId" [attr.aria-pressed]="!!d.favoriteId" (click)="toggleFavorite(d)">
        <app-icon name="star" /> {{ d.favoriteId ? 'In your favorites' : 'Add to favorites' }}
      </button>

      <h2>Bought before</h2>
      <dl>
        @for (p of d.purchases; track $index) {
          <div>
            <dt>{{ p.date | date: 'd MMM y' }}{{ p.store ? ' · ' + p.store : '' }}</dt>
            <dd>{{ quantity(p.quantity, p.unit) }}{{ p.price === null ? '' : ' · ' + p.price.toFixed(2) + ' €' }}</dd>
          </div>
        }
      </dl>
      @if (using(); as kind) {
        <app-consume-sheet [item]="d.item" [kind]="kind" (done)="consumed(d.item.name, kind, $event)" (closed)="using.set(null)" />
      }
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; margin-top: 1rem; }
    .field { margin-top: 1rem; }
    table { width: 100%; border-collapse: collapse; font-variant-numeric: tabular-nums; }
    th { font-weight: 500; text-align: left; }
    td, thead th { text-align: right; }
    th, td, dl div { padding: 0.5rem 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    dl { margin: 0; }
    dl div { display: flex; justify-content: space-between; gap: 1rem; }
    dd { margin: 0; text-align: right; font-variant-numeric: tabular-nums; }
    .food { display: grid; gap: 1rem; margin-top: 1rem; }
    .food [name='foodName'] { width: 100%; }
    .nutrition { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .nutrition input { width: 100%; }
    .correct { margin-top: 0.5rem; }
    .favorite { display: inline-flex; align-items: center; gap: 0.5rem; margin-top: 1.25rem; padding: 0.5rem 1rem;
                border: 1px solid var(--mat-sys-outline); border-radius: 999px; background: none; color: inherit; font: inherit;
                font-weight: 600; cursor: pointer; }
    .favorite.on { border-color: transparent; background: var(--mat-sys-primary-container); color: var(--mat-sys-on-primary-container);
                   --icon-fill: currentColor; }
  `,
})
export class ItemDetailPage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly id = input.required<string>();

  protected readonly locations = LOCATIONS;
  protected readonly detail = signal<InventoryDetail | null>(null);
  protected readonly using = signal<ConsumptionKind | null>(null);
  protected readonly food = signal<FoodForm | null>(null);
  protected readonly kinds = KINDS;
  private readonly undo = inject(Undo);
  protected readonly error = signal('');
  protected readonly days = (n: number) => (n === 0 ? 'use today' : n < 0 ? formatDaysLeft(n) : `${formatDaysLeft(n)} left`);
  protected readonly quantity = formatQuantity;
  protected readonly pack = (d: InventoryDetail, value: number, unit: string) =>
    d.perPack.incomplete ? '–' : `${Math.round(value)} ${unit}`;

  ngOnInit(): void {
    void this.run(async () => undefined);
  }

  protected edit = (change: ItemEdit) => this.run(() => this.api.editItem(this.id(), change));
  /** A favorite food is added with one tap: one piece, or 100 g or ml. */
  protected toggleFavorite = (d: InventoryDetail) =>
    this.run(() => d.favoriteId
      ? this.api.removeFavorite(d.favoriteId)
      : this.api.saveFoodFavorite({ productId: d.product.id, quantity: d.item.unit === 'Pcs' ? 1 : 100, unit: d.item.unit }));

  protected async consumed(name: string, kind: ConsumptionKind, result: ConsumeResult): Promise<void> {
    this.using.set(null);
    const reload = () => this.run(async () => undefined);
    this.undo.offer(name, kind, result, () => void reload());
    if (result.status === 'Active') await reload();
    else await this.router.navigateByUrl('/inventory');
  }

  protected startEditing(d: InventoryDetail): void {
    const n = d.product.per100;
    this.food.set({ name: d.product.name, category: d.product.category, kcal: n?.kcal ?? null, protein: n?.proteinG ?? null,
      carbs: n?.carbsG ?? null, fat: n?.fatG ?? null });
  }

  protected async saveFood(d: InventoryDetail): Promise<void> {
    const f = this.food()!;
    const numbers = [f.kcal, f.protein, f.carbs, f.fat];
    if (numbers.some((v) => v === null) && numbers.some((v) => v !== null)) {
      this.error.set('Fill in all four nutrition values, or leave them all empty.');
      return;
    }
    const n = d.product.per100;
    await this.run(async () => {
      await this.api.editFood(this.id(), {
        name: f.name.trim(),
        category: f.category,
        per100: f.kcal === null ? null
          : { fiberG: null, sugarG: null, saltG: null, ...n, kcal: f.kcal, proteinG: f.protein!, carbsG: f.carbs!, fatG: f.fat! },
      });
      this.food.set(null);
    });
  }

  /** Does something, then shows the item as it is now. */
  private async run(action: () => Promise<unknown>): Promise<void> {
    try {
      await action();
      this.detail.set(await this.api.item(this.id()));
      this.error.set('');
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
