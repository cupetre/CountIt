import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Undo } from '../../core/undo';
import { Api, errorText, InventoryItem, LOCATIONS, StorageLocation } from '../../core/api/api';
import { Eaten, ItemListComponent } from './item-list.component';

@Component({
  selector: 'app-inventory-page',
  imports: [ItemListComponent, MatButtonModule, RouterLink],
  template: `
    <header>
      <h1>Inventory</h1>
      <a mat-flat-button routerLink="/inventory/add">Add food</a>
    </header>
    <div class="choices" role="group" aria-label="Show">
      @for (p of places; track p) {
        <button type="button" [attr.aria-pressed]="place() === p" (click)="place.set(p)">{{ p }}</button>
      }
    </div>
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    } @else if (items(); as all) {
      @if (shown().length) {
        <app-item-list [items]="shown()" (eaten)="eaten($event)" (removed)="load()" />
      } @else if (all.length) {
        <p>Nothing here.</p>
      } @else {
        <p>Nothing at home yet. <a routerLink="/scan">Scan a receipt</a> or <a routerLink="/inventory/add">add food</a> yourself.</p>
      }
    }
  `,
  styles: `
    header { display: flex; justify-content: space-between; align-items: center; }
    h1 { margin: 0; }
    .choices { margin: 1rem 0; }
  `,
})
export class InventoryPage {
  private readonly api = inject(Api);
  private readonly undo = inject(Undo);

  protected readonly places: ('All' | StorageLocation)[] = ['All', ...LOCATIONS];
  protected readonly place = signal<'All' | StorageLocation>('All');
  protected readonly items = signal<InventoryItem[] | null>(null);
  protected readonly error = signal('');
  protected readonly shown = computed(() =>
    (this.items() ?? []).filter((i) => this.place() === 'All' || i.location === this.place()),
  );

  constructor() {
    void this.load();
  }

  protected eaten({ item, result }: Eaten): void {
    void this.load();
    this.undo.offer(item.name, 'Eaten', result, () => void this.load());
  }

  protected async load(): Promise<void> {
    try {
      this.items.set(await this.api.inventory());
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
