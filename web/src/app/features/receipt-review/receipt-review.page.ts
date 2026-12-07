import { booleanAttribute, Component, computed, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { Api, errorText, LineEdit, Receipt } from '../../core/api/api';
import { ReceiptLineComponent } from './receipt-line.component';

@Component({
  selector: 'app-receipt-review-page',
  imports: [DatePipe, MatButtonModule, MatProgressBarModule, ReceiptLineComponent, RouterLink],
  template: `
    @if (seen()) {
      <p class="notice">You've already scanned this receipt.</p>
    }
    @if (receipt(); as r) {
      <h1>{{ r.store ?? 'Your receipt' }}</h1>
      @if (r.purchasedAt) {
        <p class="muted">{{ r.purchasedAt | date: 'd MMM y, HH:mm' }} · {{ r.total?.toFixed(2) }} €</p>
      }
      @switch (r.status) {
        @case ('ParseFailed') {
          <p class="error">{{ r.error }}</p>
          <button mat-flat-button (click)="retry()">Try again</button>
        }
        @case ('Duplicate') {
          <p>Looks like a receipt you've already added.</p>
          <a mat-stroked-button routerLink="/inventory">Go to inventory</a>
        }
        @case ('Committed') {
          <p>Added to your <a routerLink="/inventory">inventory</a>.</p>
        }
        @case ('NeedsReview') {
          <p>Check the ones marked “?”. Pantry remembers them for next time.</p>
          @if (unsure().length > 1) {
            <button mat-stroked-button [disabled]="busy()" (click)="confirmAll()">Everything looks right</button>
          }
        }
        @case ('Ready') {
          <p>Everything was recognised.</p>
        }
        @default {
          <p role="status">Reading your receipt. The first few take a minute or two.</p>
          <mat-progress-bar mode="indeterminate" aria-label="Reading receipt" />
        }
      }
      @for (line of r.status === 'ParseFailed' ? [] : r.lines; track line.id) {
        <app-receipt-line [line]="line" [locked]="!editable()" (edited)="edit(line.id, $event)" />
      }
      @if (editable()) {
        <div class="add">
          <button mat-flat-button [disabled]="!canAdd() || busy()" (click)="add()">
            Add {{ foodCount() }} {{ foodCount() === 1 ? 'item' : 'items' }}
          </button>
        </div>
      }
    }
    @if (receipt()) {
      <div class="remove">
        @if (deleting()) {
          <button mat-flat-button (click)="remove()">Yes, delete it</button>
          <button mat-button (click)="deleting.set(false)">Keep it</button>
        } @else {
          <button mat-button (click)="deleting.set(true)">Delete receipt</button>
        }
      </div>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    .notice { padding: 0.75rem 1rem; border-radius: 0.5rem; background: var(--mat-sys-secondary-container); }
    .add { position: sticky; z-index: 1; bottom: calc(4rem + env(safe-area-inset-bottom)); padding: 0.75rem 0;
           background: var(--mat-sys-surface); border-top: 1px solid var(--mat-sys-outline-variant); }
    .add button { width: 100%; }
    .remove { display: flex; gap: 0.5rem; margin-top: 2rem; }
    app-receipt-line:first-of-type { margin-top: 1rem; }
  `,
})
export class ReceiptReviewPage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);

  readonly id = input.required<string>();
  readonly seen = input(false, { transform: booleanAttribute });

  protected readonly receipt = signal<Receipt | null>(null);
  protected readonly busy = signal(false);
  protected readonly deleting = signal(false);
  protected readonly error = signal('');
  private readonly food = computed(() => this.receipt()?.lines.filter((l) => l.isFood) ?? []);
  protected readonly foodCount = computed(() => this.food().length);
  protected readonly unsure = computed(() => this.food().filter((l) => !l.confirmed));
  protected readonly canAdd = computed(() => this.unsure().length === 0);
  protected readonly editable = computed(() => ['Ready', 'NeedsReview'].includes(this.receipt()?.status ?? ''));
  private timer?: ReturnType<typeof setTimeout>;
  private left = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.left = true;
      clearTimeout(this.timer);
    });
  }

  ngOnInit(): void {
    void this.load();
  }

  private async load(): Promise<void> {
    let reading = true;
    try {
      const receipt = await this.api.receipt(this.id());
      this.receipt.set(receipt);
      this.error.set('');
      reading = receipt.status === 'Uploaded' || receipt.status === 'Parsing';
    } catch (e) {
      this.error.set(errorText(e));
    }
    if (reading && !this.left) this.timer = setTimeout(() => void this.load(), 2000);
  }

  protected edit = (lineId: string, change: LineEdit) =>
    this.run(async () => {
      await this.api.editLine(this.id(), lineId, change);
      await this.load();
    });

  protected confirmAll = () =>
    this.run(async () => {
      for (const line of this.unsure()) await this.api.editLine(this.id(), line.id, {});
      await this.load();
    });

  protected remove = () =>
    this.run(async () => {
      await this.api.deleteReceipt(this.id());
      await this.router.navigateByUrl('/scan');
    });

  protected retry = () =>
    this.run(async () => {
      await this.api.retryReceipt(this.id());
      await this.load();
    });

  protected add = () =>
    this.run(async () => {
      await this.api.commitReceipt(this.id());
      await this.router.navigateByUrl('/inventory');
    });

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    try {
      await action();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
