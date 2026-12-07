import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, Invite } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';

/** The owner lets people in by email. Only these emails can make an account. */
@Component({
  selector: 'app-invites-page',
  imports: [FormsModule, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/more"><app-icon name="back" /> More</a>
    <h1>Invite people</h1>
    <p class="muted">
      Add someone's email, then send them this app's address. They tap "Invited? Create your account" and use the same email.
      Everyone shares the food database. Their pantry, meals, recipes and weight stay their own.
    </p>

    <form (ngSubmit)="add()">
      <label class="field">Email <input type="email" name="email" required autocomplete="off" [(ngModel)]="email" /></label>
      <button mat-flat-button [disabled]="busy() || !email.trim()">Invite</button>
    </form>
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }

    @if (list().length) {
      <ul>
        @for (i of list(); track i.email) {
          <li>
            <span class="email">{{ i.email }}</span>
            @if (i.joined) {
              <span class="muted">Joined</span>
            } @else {
              <span class="muted">Not joined yet</span>
              <button mat-button type="button" (click)="remove(i)" [attr.aria-label]="'Take back the invite for ' + i.email">Take back</button>
            }
          </li>
        }
      </ul>
    } @else if (loaded()) {
      <p class="muted">Nobody invited yet.</p>
    }
  `,
  styles: `
    form { display: grid; grid-template-columns: 1fr auto; gap: 0.75rem; align-items: end; margin-top: 1rem; }
    form input { width: 100%; }
    ul { list-style: none; padding: 0; margin-top: 1.5rem; display: grid; gap: 0.5rem; }
    li { display: flex; align-items: center; gap: 0.75rem; flex-wrap: wrap; min-height: 3rem; }
    .email { flex: 1; overflow-wrap: anywhere; }
  `,
})
export class InvitesPage {
  private readonly api = inject(Api);
  protected email = '';
  protected readonly list = signal<Invite[]>([]);
  protected readonly loaded = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      this.list.set(await this.api.invites());
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.loaded.set(true);
    }
  }

  protected async add(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      const invite = await this.api.invite(this.email);
      this.list.update((l) => [...l, invite]);
      this.email = '';
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(invite: Invite): Promise<void> {
    this.error.set('');
    try {
      await this.api.uninvite(invite.email);
      this.list.update((l) => l.filter((i) => i !== invite));
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
