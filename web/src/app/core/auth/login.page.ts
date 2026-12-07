import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router } from '@angular/router';
import { AuthService } from './auth.service';

@Component({
  selector: 'app-login-page',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule],
  template: `
    <main>
      <h1>Pantry</h1>
      <p class="muted">What you have, and what to eat first.</p>
      <form (ngSubmit)="submit()">
        <mat-form-field>
          <mat-label>Email</mat-label>
          <input matInput type="email" name="email" autocomplete="username" required [(ngModel)]="email" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>Password</mat-label>
          <input
            matInput
            type="password"
            name="password"
            required
            [autocomplete]="creating() ? 'new-password' : 'current-password'"
            [(ngModel)]="password"
          />
          @if (creating()) {
            <mat-hint>At least 10 characters</mat-hint>
          }
        </mat-form-field>
        @if (error()) {
          <p class="error" role="alert">{{ error() }}</p>
        }
        <button mat-flat-button [disabled]="busy()">{{ creating() ? 'Create account' : 'Sign in' }}</button>
        <button mat-button type="button" (click)="toggle()">
          {{ creating() ? 'I already have an account' : 'Invited? Create your account' }}
        </button>
      </form>
    </main>
  `,
  styles: `
    main { max-width: 24rem; margin: 0 auto; padding: 18vh 1rem 2rem; }
    h1 { font-size: 2.5rem; }
    form { display: grid; gap: 0.75rem; margin-top: 2rem; }
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected email = '';
  protected password = '';
  protected readonly creating = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected toggle(): void {
    this.creating.update((c) => !c);
    this.error.set('');
  }

  protected async submit(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      if (this.creating()) await this.auth.register(this.email, this.password);
      else await this.auth.login(this.email, this.password);
      await this.router.navigateByUrl('/today');
    } catch (e) {
      this.error.set(this.describe(e));
    } finally {
      this.busy.set(false);
    }
  }

  private describe(e: unknown): string {
    const res = e as HttpErrorResponse;
    if (res.status === 401) return 'Wrong email or password.';
    if (res.status === 403) return res.error?.detail ?? 'Only invited people can make an account here.';
    const details = Object.values((res.error?.errors ?? {}) as Record<string, string[]>).flat();
    return details[0] ?? "Can't reach the server. Check your connection and try again.";
  }
}
