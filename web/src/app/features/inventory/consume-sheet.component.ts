import { afterNextRender, Component, computed, ElementRef, inject, input, linkedSignal, output, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, ConsumeResult, ConsumptionKind, errorText, InventoryItem } from '../../core/api/api';
import { formatQuantity } from '../../core/format';

const VERBS: Record<ConsumptionKind, string> = { Eaten: 'Ate', Cooked: 'Cooked', Wasted: 'Throw out' };

/** Opens with everything that's left already chosen, so one more tap logs it. */
@Component({
  selector: 'app-consume-sheet',
  imports: [FormsModule, MatButtonModule],
  template: `
    <dialog #dialog aria-labelledby="sheet-title" (close)="closed.emit()" (click)="closeOnBackdrop($event)">
      <form (ngSubmit)="confirm()">
        <h2 id="sheet-title">{{ item().name }}</h2>
        @if (kind() !== 'Wasted') {
          <div class="choices">
            <button type="button" [attr.aria-pressed]="amount() === item().quantityLeft" (click)="amount.set(item().quantityLeft)">
              All
            </button>
            <button type="button" [attr.aria-pressed]="amount() === half()" (click)="amount.set(half())">Half</button>
          </div>
          <label class="field">
            Or an exact amount ({{ unit() }})
            <input type="number" name="amount" min="0.1" step="any" inputmode="decimal" required [(ngModel)]="amount" />
          </label>
        }
        @if (error()) {
          <p class="error" role="alert">{{ error() }}</p>
        }
        <button mat-flat-button [disabled]="busy() || !(amount() > 0)">{{ label() }}</button>
        <button mat-button type="button" (click)="closed.emit()">Cancel</button>
      </form>
    </dialog>
  `,
  styles: `
    dialog { width: 100%; max-width: 40rem; margin: auto auto 0; padding: 1.25rem 1rem calc(1rem + env(safe-area-inset-bottom));
             border: 0; border-radius: 1rem 1rem 0 0; background: var(--mat-sys-surface-container-high);
             color: var(--mat-sys-on-surface); }
    dialog::backdrop { background: rgb(0 0 0 / 45%); }
    form { display: grid; gap: 1rem; }
    h2 { margin: 0; }
  `,
})
export class ConsumeSheetComponent {
  private readonly api = inject(Api);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  readonly item = input.required<InventoryItem>();
  readonly kind = input<ConsumptionKind>('Eaten');
  readonly done = output<ConsumeResult>();
  readonly closed = output<void>();

  protected readonly amount = linkedSignal(() => this.item().quantityLeft);
  protected readonly half = computed(() => Math.round(this.item().quantityLeft * 5) / 10);
  protected readonly unit = computed(() => ({ G: 'g', Ml: 'ml', Pcs: 'pieces' })[this.item().unit]);
  protected readonly label = computed(() => `${VERBS[this.kind()]} ${formatQuantity(this.amount(), this.item().unit)}`);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  constructor() {
    afterNextRender(() => {
      const dialog = this.dialog().nativeElement;
      if (dialog.showModal) dialog.showModal();
      else dialog.setAttribute('open', '');
    });
  }

  protected closeOnBackdrop(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) this.closed.emit();
  }

  protected async confirm(): Promise<void> {
    this.busy.set(true);
    try {
      this.done.emit(await this.api.consume(this.item().id, this.amount(), this.kind()));
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
