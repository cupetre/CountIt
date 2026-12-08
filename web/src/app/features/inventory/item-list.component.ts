import { Component, inject, input, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, ConsumeResult, errorText, InventoryItem } from '../../core/api/api';
import { formatDaysLeft, formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';
import { ConsumeSheetComponent } from './consume-sheet.component';

export interface Eaten {
  item: InventoryItem;
  result: ConsumeResult;
}

@Component({
  selector: 'app-item-list',
  imports: [ConsumeSheetComponent, IconComponent, MatButtonModule, RouterLink],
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
          @if (removing() === i.id) {
            <button mat-button type="button" (click)="removing.set(null)">Keep</button>
            <button mat-flat-button type="button" class="danger" [disabled]="busy()" (click)="remove(i)">Remove</button>
          } @else {
            <button mat-stroked-button (click)="eating.set(i)">Ate it</button>
            <button type="button" class="icon" [attr.aria-label]="'Remove ' + i.name" (click)="removing.set(i.id)">
              <app-icon name="remove" />
            </button>
          }
        </li>
      }
    </ul>
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
    @if (eating(); as i) {
      <app-consume-sheet [item]="i" (done)="done(i, $event)" (closed)="eating.set(null)" />
    }
  `,
  styles: `
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; gap: 0.5rem; border-top: 1px solid var(--mat-sys-outline-variant); }
    a { flex: 1; min-width: 0; display: flex; align-items: center; gap: 0.75rem; padding: 0.75rem 0; color: inherit;
        text-decoration: none; }
    .days { flex: none; width: 4.75rem; padding: 0.25rem 0; border-radius: 0.375rem; text-align: center; font-size: 0.8125rem;
            font-weight: 650; background: var(--mat-sys-surface-container-high); }
    .days.soon { background: var(--soon); color: var(--on-badge); }
    .days.urgent { background: var(--urgent); color: var(--on-badge); }
    .name { min-width: 0; overflow-wrap: anywhere; line-height: 1.3; }
    small { display: block; color: var(--mat-sys-on-surface-variant); }
    button { flex: none; }
    .icon { display: grid; place-items: center; width: 2.75rem; height: 2.75rem; padding: 0; border: 0; border-radius: 50%;
            background: none; color: var(--mat-sys-on-surface-variant); cursor: pointer; }
    .icon:hover { background: var(--mat-sys-surface-container-high); }
    .danger { --mat-button-filled-container-color: var(--mat-sys-error); --mat-button-filled-label-text-color: var(--mat-sys-on-error); }
  `,
})
export class ItemListComponent {
  private readonly api = inject(Api);
  readonly items = input.required<InventoryItem[]>();
  /** The page reloads and offers undo. The list can't: it may be gone once its last item is eaten. */
  readonly eaten = output<Eaten>();
  /** Taken out without counting as eaten or wasted. The page reloads. */
  readonly removed = output<InventoryItem>();

  protected readonly eating = signal<InventoryItem | null>(null);
  /** The item asking "Remove?", so one stray tap never deletes anything. */
  protected readonly removing = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected done(item: InventoryItem, result: ConsumeResult): void {
    this.eating.set(null);
    this.eaten.emit({ item, result });
  }

  protected async remove(item: InventoryItem): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.removeItem(item.id);
      this.removing.set(null);
      this.removed.emit(item);
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected readonly days = formatDaysLeft;
  protected readonly quantity = (i: InventoryItem) => formatQuantity(i.quantityLeft, i.unit);
  protected readonly level = (days: number) => (days <= 1 ? 'urgent' : days <= 3 ? 'soon' : 'fine');
}
