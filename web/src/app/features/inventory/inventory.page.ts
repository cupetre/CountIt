import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, errorText, InventoryItem, LOCATIONS, StorageLocation } from '../../core/api/api';
import { ItemListComponent } from './item-list.component';

@Component({
  selector: 'app-inventory-page',
  imports: [ItemListComponent, RouterLink],
  template: `
    <h1>Inventory</h1>
    <div class="choices" role="group" aria-label="Show">
      @for (p of places; track p) {
        <button type="button" [attr.aria-pressed]="place() === p" (click)="place.set(p)">{{ p }}</button>
      }
    </div>
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    } @else if (items(); as all) {
      @if (shown().length) {
        <app-item-list [items]="shown()" (changed)="load()" />
      } @else if (all.length) {
        <p>Nothing here.</p>
      } @else {
        <p>Nothing at home yet. <a routerLink="/scan">Scan a receipt</a> to fill it.</p>
      }
    }
  `,
  styles: `.choices { margin: 1rem 0; }`,
})
export class InventoryPage {
  private readonly api = inject(Api);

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

  protected async load(): Promise<void> {
    try {
      this.items.set(await this.api.inventory());
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
