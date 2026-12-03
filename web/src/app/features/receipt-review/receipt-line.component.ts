import { Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, errorText, LineEdit, LOCATIONS, Product, ReceiptLine } from '../../core/api/api';
import { formatQuantity } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';

const UNIT_NAMES = { G: 'grams', Ml: 'millilitres', Pcs: 'pieces' };

@Component({
  selector: 'app-receipt-line',
  imports: [FormsModule, IconComponent, MatButtonModule],
  template: `
    <button type="button" class="summary" [disabled]="locked()" [attr.aria-expanded]="expanded()" (click)="toggle()">
      <span class="state" [class.done]="line().confirmed">
        @if (line().confirmed) {
          <app-icon name="check" />
        } @else {
          ?
        }
      </span>
      <span class="name">
        {{ line().isFood ? line().productName : line().rawText }}
        <small>{{ line().isFood ? line().rawText + ' · ' + quantityText() : 'Not food' }}</small>
      </span>
      <span class="price">{{ line().lineTotal.toFixed(2) }} €</span>
    </button>

    @if (expanded()) {
      <form (ngSubmit)="save()">
        <div class="field">
          <button mat-stroked-button type="button" (click)="searching.set(!searching())">Pick another product</button>
        </div>
        @if (searching()) {
          <div class="search">
            <input name="q" placeholder="Product name" aria-label="Product name" [(ngModel)]="query"
                   (keydown.enter)="$event.preventDefault(); search()" />
            <button mat-button type="button" (click)="search()">Search</button>
          </div>
          @if (searchState()) {
            <p class="muted" role="status">{{ searchState() }}</p>
          }
          <ul>
            @for (p of results(); track p.id) {
              <li>
                <button mat-button type="button" (click)="save({ productId: p.id })">
                  {{ p.name }}{{ p.brand ? ' · ' + p.brand : '' }}
                </button>
              </li>
            }
          </ul>
        }

        <label class="field">
          Amount in {{ unitName() }}
          <input type="number" name="quantity" min="0.1" step="any" inputmode="decimal" required [(ngModel)]="quantity" />
        </label>

        <fieldset>
          <legend>Where does it go?</legend>
          <div class="choices">
            @for (l of locations; track l) {
              <button type="button" [attr.aria-pressed]="location() === l" (click)="location.set(l)">{{ l }}</button>
            }
          </div>
        </fieldset>

        <label class="field">
          Label date, if it has one
          <input type="date" name="label" [(ngModel)]="labelExpiry" />
        </label>

        <div class="actions">
          <button mat-flat-button>Looks right</button>
          <button mat-button type="button" (click)="save({ isFood: false })">Not food</button>
        </div>
      </form>
    }
  `,
  styles: `
    :host { display: block; border-top: 1px solid var(--mat-sys-outline-variant); }
    .summary { display: flex; align-items: center; gap: 0.75rem; width: 100%; padding: 0.75rem 0; border: 0; background: none;
               color: inherit; font: inherit; text-align: left; }
    .summary:enabled { cursor: pointer; }
    .state { flex: none; display: grid; place-items: center; width: 1.75rem; height: 1.75rem; border-radius: 50%;
             background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-tertiary-container); font-weight: 700; }
    .state.done { background: none; color: var(--mat-sys-primary); }
    .name { flex: 1; min-width: 0; overflow-wrap: anywhere; }
    small { display: block; color: var(--mat-sys-on-surface-variant); }
    .price { font-variant-numeric: tabular-nums; white-space: nowrap; }
    form { display: grid; gap: 1rem; padding: 0 0 1.25rem 2.5rem; }
    .search { display: flex; gap: 0.5rem; }
    .search input { flex: 1; min-width: 0; }
    ul { list-style: none; margin: 0; padding: 0; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
  `,
})
export class ReceiptLineComponent {
  private readonly api = inject(Api);
  readonly line = input.required<ReceiptLine>();
  readonly locked = input(false);
  readonly edited = output<LineEdit>();

  protected readonly locations = LOCATIONS;
  protected readonly expanded = linkedSignal(() => !this.line().confirmed && !this.locked());
  protected readonly quantity = linkedSignal(() => this.line().quantity);
  protected readonly location = linkedSignal(() => this.line().location);
  protected readonly labelExpiry = linkedSignal(() => this.line().labelExpiry ?? '');
  protected readonly quantityText = computed(() => formatQuantity(this.line().quantity, this.line().unit));
  protected readonly unitName = computed(() => UNIT_NAMES[this.line().unit]);

  protected readonly searching = signal(false);
  protected readonly query = signal('');
  protected readonly results = signal<Product[]>([]);
  protected readonly searchState = signal('');

  protected toggle(): void {
    // Something that isn't food can be opened again, in case it is.
    this.expanded.update((e) => !e);
  }

  protected save(change: LineEdit = {}): void {
    this.edited.emit({
      quantity: this.quantity(),
      location: this.location(),
      labelExpiry: this.labelExpiry() || null,
      isFood: true,
      ...change,
    });
  }

  protected async search(): Promise<void> {
    this.searchState.set('Searching…');
    try {
      this.results.set(await this.api.searchProducts(this.query(), this.line().category));
      this.searchState.set(this.results().length ? '' : 'Nothing found. Try a shorter name.');
    } catch (e) {
      this.searchState.set(errorText(e));
    }
  }
}
