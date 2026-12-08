import { Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-more-page',
  imports: [MatButtonModule, RouterLink],
  template: `
    <h1>More</h1>
    <p class="muted">Signed in as {{ auth.user()?.email }}</p>
    <div class="actions">
      <a mat-flat-button routerLink="/more/feedback">Report a problem or idea</a>
      <a mat-stroked-button routerLink="/meals">Meals everyone added</a>
      <a mat-stroked-button routerLink="/more/settings">Your profile and targets</a>
      <a mat-stroked-button routerLink="/progress">Progress: weight and stats</a>
      <a mat-stroked-button routerLink="/inventory/check">Weekly fridge check</a>
      @if (auth.user()?.isOwner) {
        <a mat-stroked-button routerLink="/more/invites">Invite people</a>
        <a mat-stroked-button routerLink="/more/feedback/inbox">Feedback from testers</a>
      }
      <button mat-stroked-button (click)="logout()">Sign out</button>
    </div>
    <p class="credit">
      Product data from <a href="https://openfoodfacts.org" target="_blank" rel="noopener">Open Food Facts</a>, under the Open
      Database License. Plain foods from USDA FoodData Central.
    </p>
  `,
  styles: `.actions { display: grid; gap: 0.75rem; margin-top: 1.5rem; }
    .credit { margin-top: 2rem; font-size: 0.875rem; }`,
})
export class MorePage {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected async logout(): Promise<void> {
    await this.auth.logout();
    await this.router.navigateByUrl('/login');
  }
}
