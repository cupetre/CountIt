import { Component, input, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { ConsumeResult, InventoryItem } from '../../core/api/api';

export interface Eaten {
  item: InventoryItem;
  result: ConsumeResult;
}
import { formatDaysLeft, formatQuantity } from '../../core/format';
import { ConsumeSheetComponent } from './consume-sheet.component';

@Component({
  selector: 'app-item-list',
  imports: [ConsumeSheetComponent, MatButtonModule, RouterLink],
  template: `
    <ul>
      @for (i of items(); track i.id) {
        <li>
          <a [routerLink]="['/inventory', i.id]">
            <span class="days" [class]="level(i.daysLeft)">{{ days(i.daysLeft) }}</span>
            <span class="name">
              {{ i.name }}
              <small>{{ quantity(i) }}{{ i.nutriScore ? ' · Nutri-Score ' + i.nutriScore : '' }}</small>
            </span>
          </a>
          <button mat-stroked-button (click)="eating.set(i)">Ate it</button>
        </li>
      }
    </ul>
    @if (eating(); as i) {
      <app-consume-sheet [item]="i" (done)="done(i, $event)" (closed)="eating.set(null)" />
    }
  `,
  styles: `
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; gap: 0.75rem; border-top: 1px solid var(--mat-sys-outline-variant); }
    a { flex: 1; min-width: 0; display: flex; align-items: center; gap: 0.75rem; padding: 0.75rem 0; color: inherit;
        text-decoration: none; }
    .days { flex: none; width: 4.75rem; padding: 0.25rem 0; border-radius: 0.375rem; text-align: center; font-size: 0.8125rem;
            font-weight: 650; background: var(--mat-sys-surface-container-high); }
    .days.soon { background: var(--soon); color: var(--on-badge); }
    .days.urgent { background: var(--urgent); color: var(--on-badge); }
    .name { min-width: 0; overflow-wrap: anywhere; line-height: 1.3; }
    small { display: block; color: var(--mat-sys-on-surface-variant); }
    button { flex: none; }
  `,
})
export class ItemListComponent {
  readonly items = input.required<InventoryItem[]>();
  /** The page reloads and offers undo. The list can't: it may be gone once its last item is eaten. */
  readonly eaten = output<Eaten>();

  protected readonly eating = signal<InventoryItem | null>(null);

  protected done(item: InventoryItem, result: ConsumeResult): void {
    this.eating.set(null);
    this.eaten.emit({ item, result });
  }
  protected readonly days = formatDaysLeft;
  protected readonly quantity = (i: InventoryItem) => formatQuantity(i.quantityLeft, i.unit);
  protected readonly level = (days: number) => (days <= 1 ? 'urgent' : days <= 3 ? 'soon' : 'fine');
}
