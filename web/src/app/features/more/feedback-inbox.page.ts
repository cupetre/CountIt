import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, FeedbackNote } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';

const LABELS = { Bug: 'Problem', Idea: 'Idea', Other: 'Other' } as const;

/** The owner's weekly read: what testers ran into and asked for. */
@Component({
  selector: 'app-feedback-inbox-page',
  imports: [DatePipe, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/more/feedback"><app-icon name="back" /> Report a problem</a>
    <h1>Feedback from testers</h1>
    <div class="choices" role="group" aria-label="Show">
      <button type="button" [attr.aria-pressed]="!showAll()" (click)="showAll.set(false)">To look at ({{ open().length }})</button>
      <button type="button" [attr.aria-pressed]="showAll()" (click)="showAll.set(true)">All ({{ all().length }})</button>
    </div>
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
    <ul>
      @for (f of shown(); track f.id) {
        <li [class.done]="f.done">
          <p class="meta">
            <span class="kind" [class]="f.kind">{{ labels[f.kind] }}</span>
            {{ f.from }} · {{ f.sentAt | date: 'EEE d MMM, HH:mm' }}{{ f.page ? ' · on ' + f.page : '' }}
          </p>
          <p class="text">{{ f.text }}</p>
          <button mat-button type="button" (click)="mark(f, !f.done)">{{ f.done ? 'Look at it again' : 'Handled' }}</button>
        </li>
      } @empty {
        @if (loaded()) {
          <li class="none muted">{{ showAll() ? 'Nothing sent yet.' : 'All caught up.' }}</li>
        }
      }
    </ul>
  `,
  styles: `
    ul { list-style: none; margin: 1rem 0 0; padding: 0; display: grid; gap: 0.75rem; }
    li { padding: 1rem; border-radius: 1rem; background: var(--mat-sys-surface-container); }
    li.done { opacity: 0.6; }
    li.none { background: none; padding: 0; }
    p { margin: 0; }
    .meta { font-size: 0.8125rem; color: var(--mat-sys-on-surface-variant); }
    .kind { display: inline-block; margin-right: 0.375rem; padding: 0.125rem 0.5rem; border-radius: 999px; font-weight: 650;
            background: var(--mat-sys-surface-container-highest); color: var(--mat-sys-on-surface); }
    .kind.Bug { background: var(--urgent); color: var(--on-badge); }
    .kind.Idea { background: var(--mat-sys-primary-container); color: var(--mat-sys-on-primary-container); }
    .text { margin: 0.5rem 0 0.25rem; white-space: pre-wrap; overflow-wrap: anywhere; }
  `,
})
export class FeedbackInboxPage {
  private readonly api = inject(Api);
  protected readonly labels = LABELS;
  protected readonly all = signal<FeedbackNote[]>([]);
  protected readonly showAll = signal(false);
  protected readonly loaded = signal(false);
  protected readonly error = signal('');
  protected readonly open = computed(() => this.all().filter((f) => !f.done));
  protected readonly shown = computed(() => (this.showAll() ? this.all() : this.open()));

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      this.all.set(await this.api.feedback());
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.loaded.set(true);
    }
  }

  protected async mark(note: FeedbackNote, done: boolean): Promise<void> {
    this.error.set('');
    try {
      await this.api.markFeedback(note.id, done);
      this.all.update((list) => list.map((f) => (f.id === note.id ? { ...f, done } : f)));
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
