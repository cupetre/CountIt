import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, input, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Api, ConsumptionKind, errorText, InventoryDetail, ItemEdit, LOCATIONS } from '../../core/api/api';
import { formatDaysLeft, formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';
import { ConsumeSheetComponent } from './consume-sheet.component';

@Component({
  selector: 'app-item-detail-page',
  imports: [ConsumeSheetComponent, DatePipe, DecimalPipe, IconComponent, MatButtonModule, RouterLink],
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

      <h2>Your rating</h2>
      <div class="stars">
        @for (n of [1, 2, 3, 4, 5]; track n) {
          <button type="button" [class.on]="n <= (d.rating ?? 0)" [attr.aria-pressed]="n === d.rating"
                  [attr.aria-label]="n + ' out of 5'" (click)="rate(d, n)"><app-icon name="star" /></button>
        }
      </div>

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
        <app-consume-sheet [item]="d.item" [kind]="kind" (done)="consumed($event.status)" (closed)="using.set(null)" />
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
    .stars button { padding: 0.5rem; border: 0; background: none; color: var(--mat-sys-outline); cursor: pointer; }
    .stars .on { color: var(--mat-sys-primary); --icon-fill: currentColor; }
  `,
})
export class ItemDetailPage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly id = input.required<string>();

  protected readonly locations = LOCATIONS;
  protected readonly detail = signal<InventoryDetail | null>(null);
  protected readonly using = signal<ConsumptionKind | null>(null);
  protected readonly error = signal('');
  protected readonly days = (n: number) => (n === 0 ? 'use today' : n < 0 ? formatDaysLeft(n) : `${formatDaysLeft(n)} left`);
  protected readonly quantity = formatQuantity;
  protected readonly pack = (d: InventoryDetail, value: number, unit: string) =>
    d.perPack.incomplete ? '–' : `${Math.round(value)} ${unit}`;

  ngOnInit(): void {
    void this.run(async () => undefined);
  }

  protected edit = (change: ItemEdit) => this.run(() => this.api.editItem(this.id(), change));
  protected rate = (d: InventoryDetail, rating: number) => this.run(() => this.api.rateProduct(d.product.id, rating));

  protected async consumed(status: string): Promise<void> {
    this.using.set(null);
    if (status === 'Active') await this.run(async () => undefined);
    else await this.router.navigateByUrl('/inventory');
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
