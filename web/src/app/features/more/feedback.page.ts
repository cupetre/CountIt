import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, FeedbackKind } from '../../core/api/api';
import { AuthService } from '../../core/auth/auth.service';
import { PageHistory } from '../../core/page-history';
import { IconComponent } from '../../shell/icon.component';

const KINDS: [FeedbackKind, string, string][] = [
  ['Bug', "Something's wrong", 'What did you do, and what happened? For example: I tapped Ate it and nothing changed.'],
  ['Idea', 'Idea', 'What would make the app better for you?'],
  ['Other', 'Other', 'Anything else you want to tell us.'],
];

/** Testers tell the owner about problems and ideas. */
@Component({
  selector: 'app-feedback-page',
  imports: [FormsModule, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/more"><app-icon name="back" /> More</a>
    <h1>Report a problem or idea</h1>
    <p class="muted">Bugs, confusing bits, ideas, anything. Every message is read and looked at each week.</p>

    <form (ngSubmit)="send()">
      <div class="choices" role="group" aria-label="What is it?">
        @for (k of kinds; track k[0]) {
          <button type="button" [attr.aria-pressed]="kind() === k[0]" (click)="kind.set(k[0])">{{ k[1] }}</button>
        }
      </div>
      <label class="field">
        Tell us
        <textarea name="text" rows="6" maxlength="4000" [placeholder]="hint()" [(ngModel)]="text"></textarea>
      </label>
      <button mat-flat-button [disabled]="busy() || !text().trim()">Send</button>
    </form>
    @if (sent()) {
      <p class="sent" role="status">Thanks, it's sent. Keep them coming.</p>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
    @if (auth.user()?.isOwner) {
      <a mat-stroked-button class="inbox" routerLink="/more/feedback/inbox">Read what testers sent</a>
    }
  `,
  styles: `
    form { display: grid; gap: 1rem; margin-top: 1rem; }
    .field { justify-items: stretch; }
    textarea { width: 100%; }
    .sent { color: var(--mat-sys-primary); font-weight: 600; }
    .inbox { margin-top: 2rem; }
  `,
})
export class FeedbackPage {
  private readonly api = inject(Api);
  private readonly history = inject(PageHistory);
  protected readonly auth = inject(AuthService);

  protected readonly kinds = KINDS;
  protected readonly kind = signal<FeedbackKind>('Bug');
  protected readonly text = signal('');
  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly error = signal('');
  protected readonly hint = () => KINDS.find((k) => k[0] === this.kind())![2];

  protected async send(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    this.sent.set(false);
    try {
      await this.api.sendFeedback(this.kind(), this.text().trim(), this.history.lastPage());
      this.text.set('');
      this.sent.set(true);
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
