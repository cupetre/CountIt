import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, InventoryItem } from '../../core/api/api';
import { formatQuantity } from '../../core/format';

@Component({
  selector: 'app-fridge-check-page',
  imports: [DatePipe, MatButtonModule, RouterLink],
  template: `
    <h1>Fridge check</h1>
    @if (current(); as i) {
      <p class="muted">{{ index() + 1 }} of {{ items()!.length }}</p>
      <section>
        <h2>{{ i.name }}</h2>
        <p class="muted">{{ i.location }} · {{ quantity(i) }} · bought {{ i.purchasedOn | date: 'd MMM' }}</p>
        <div class="actions">
          <button mat-flat-button [disabled]="busy()" (click)="next()">Still there</button>
          <button mat-stroked-button [disabled]="busy()" (click)="set(i, half(i))">Half left</button>
          <button mat-stroked-button [disabled]="busy()" (click)="set(i, 0)">Gone</button>
        </div>
      </section>
    } @else if (items()) {
      <p>All checked. Your inventory is up to date.</p>
      <a mat-flat-button routerLink="/inventory">Back to inventory</a>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    section { margin-top: 1rem; padding: 1.25rem; border-radius: 1rem; background: var(--mat-sys-surface-container); }
    h2 { margin-top: 0; font-size: 1.375rem; }
    .actions { display: grid; gap: 0.75rem; margin-top: 1.5rem; }
  `,
})
export class FridgeCheckPage {
  private readonly api = inject(Api);

  protected readonly items = signal<InventoryItem[] | null>(null);
  protected readonly index = signal(0);
  protected readonly current = computed(() => this.items()?.[this.index()]);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly quantity = (i: InventoryItem) => formatQuantity(i.quantityLeft, i.unit);
  protected readonly half = (i: InventoryItem) => Math.round(i.quantityLeft * 5) / 10;

  constructor() {
    this.api.inventory().then(
      (items) => this.items.set(items.sort((a, b) => a.purchasedOn.localeCompare(b.purchasedOn))),
      (e) => this.error.set(errorText(e)),
    );
  }

  protected next(): void {
    this.index.update((i) => i + 1);
  }

  protected async set(item: InventoryItem, quantityLeft: number): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.editItem(item.id, { quantityLeft });
      this.next();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
