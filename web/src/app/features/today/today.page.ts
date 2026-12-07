import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Undo } from '../../core/undo';
import { Api, errorText, InventoryItem } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';
import { Eaten, ItemListComponent } from '../inventory/item-list.component';

@Component({
  selector: 'app-today-page',
  imports: [IconComponent, ItemListComponent, MatButtonModule, RouterLink],
  template: `
    <header>
      <h1>Use soon</h1>
      <a routerLink="/more" aria-label="More"><app-icon name="more" /></a>
    </header>
    @if (items(); as soon) {
      @if (soon.length) {
        <app-item-list [items]="soon" (eaten)="eaten($event)" />
      } @else {
        <p>Nothing goes off in the next 3 days.</p>
      }
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
    <a class="scan" mat-flat-button routerLink="/scan">Scan receipt</a>
    <a class="add" mat-stroked-button routerLink="/inventory/add">Add food yourself</a>
  `,
  styles: `
    header { display: flex; justify-content: space-between; align-items: start; }
    header a { padding: 0.25rem; color: inherit; }
    .scan { width: 100%; margin-top: 1.5rem; }
    .add { width: 100%; margin-top: 0.75rem; }
  `,
})
export class TodayPage {
  private readonly api = inject(Api);
  private readonly undo = inject(Undo);
  protected readonly items = signal<InventoryItem[] | null>(null);
  protected readonly error = signal('');

  constructor() {
    void this.load();
  }

  protected eaten({ item, result }: Eaten): void {
    void this.load();
    this.undo.offer(item.name, 'Eaten', result, () => void this.load());
  }

  protected async load(): Promise<void> {
    try {
      this.items.set(await this.api.useSoon());
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
