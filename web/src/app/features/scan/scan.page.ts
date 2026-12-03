import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { Api, errorText, ReceiptSummary } from '../../core/api/api';
import { TextReader } from '../../core/text-reader.service';
import { IconComponent } from '../../shell/icon.component';

@Component({
  selector: 'app-scan-page',
  imports: [IconComponent, MatProgressBarModule, RouterLink],
  template: `
    <h1>Scan a receipt</h1>
    <p class="muted">Lay it flat and get the whole receipt in the photo.</p>

    <label class="target primary" [class.busy]="uploading()">
      <app-icon name="scan" /> Take photo
      <input type="file" accept="image/*" capture="environment" [disabled]="uploading()" (change)="upload($event)" />
    </label>
    <label class="target" [class.busy]="uploading()">
      Upload a file
      <input type="file" accept="image/*,application/pdf" [disabled]="uploading()" (change)="upload($event)" />
    </label>

    <a class="target" routerLink="/inventory/add" [queryParams]="{ scan: true }">Scan a barcode instead</a>

    @if (uploading()) {
      <mat-progress-bar mode="indeterminate" aria-label="Reading the receipt" />
      <p class="muted" role="status">Reading the receipt. This can take a few seconds.</p>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }

    @if (open().length) {
      <h2>Not added yet</h2>
      <ul>
        @for (r of open(); track r.id) {
          <li>
            <a [routerLink]="['/receipts', r.id]">{{ r.store ?? 'New receipt' }}</a>
            <span class="muted">{{ r.total === null ? '' : r.total.toFixed(2) + ' €' }}</span>
          </li>
        }
      </ul>
    }
  `,
  styles: `
    .target { display: flex; align-items: center; justify-content: center; gap: 0.5rem; margin-top: 1rem; padding: 1rem;
              border: 1px solid var(--mat-sys-outline); border-radius: 0.75rem; font-weight: 600; cursor: pointer; color: inherit; text-decoration: none; }
    .target.primary { padding: 2.5rem 1rem; border: 0; background: var(--mat-sys-primary); color: var(--mat-sys-on-primary); }
    .target.busy { opacity: 0.5; }
    .target:focus-within { outline: 3px solid var(--mat-sys-tertiary); outline-offset: 2px; }
    input { position: absolute; width: 1px; height: 1px; opacity: 0; }
    mat-progress-bar, .error { margin-top: 1rem; }
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; justify-content: space-between; padding: 0.75rem 0; border-top: 1px solid var(--mat-sys-outline-variant); }
  `,
})
export class ScanPage {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly reader = inject(TextReader);

  protected readonly uploading = signal(false);
  protected readonly error = signal('');
  protected readonly open = signal<ReceiptSummary[]>([]);

  constructor() {
    this.api.receipts().then(
      (all) => this.open.set(all.filter((r) => r.status !== 'Committed' && r.status !== 'Duplicate')),
      () => undefined, // Only a shortcut list. Scanning works without it.
    );
  }

  protected async upload(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.uploading.set(true);
    this.error.set('');
    try {
      const { id } = await this.api.uploadReceipt(file, await this.reader.read(file));
      await this.router.navigate(['/receipts', id], {});
    } catch (e) {
      const existing = e instanceof HttpErrorResponse && e.status === 409 ? (e.error.existingId as string) : null;
      if (existing) await this.router.navigate(['/receipts', existing], { queryParams: { seen: true } });
      else this.error.set(errorText(e));
    } finally {
      this.uploading.set(false);
      input.value = ''; // so the same file can be picked again
    }
  }
}
