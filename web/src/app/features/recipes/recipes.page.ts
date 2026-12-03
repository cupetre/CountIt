import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, RecipeSummary } from '../../core/api/api';
import { formatMacros } from '../../core/format';

@Component({
  selector: 'app-recipes-page',
  imports: [MatButtonModule, RouterLink],
  template: `
    <header>
      <h1>Recipes</h1>
      <a mat-flat-button routerLink="/recipes/add">Add recipe</a>
    </header>
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    } @else if (recipes(); as all) {
      <ul>
        @for (r of all; track r.id) {
          <li>
            <a [routerLink]="['/recipes', r.id]">
              <strong>{{ r.title }}</strong>
              <span>{{ r.atHome }} of {{ r.ingredientCount }} ingredients at home{{ r.minutes ? ' · ' + r.minutes + ' min' : '' }}</span>
              <span>{{ macros(r.perServing) }} per serving</span>
            </a>
          </li>
        } @empty {
          <li>No recipes yet. Add one from a link, a TikTok caption or a screenshot, or type it in.</li>
        }
      </ul>
    }
  `,
  styles: `
    header { display: flex; justify-content: space-between; align-items: center; }
    h1 { margin: 0; }
    ul { list-style: none; margin: 1rem 0 0; padding: 0; }
    li { padding: 0.875rem 0; border-top: 1px solid var(--mat-sys-outline-variant); }
    a:not([mat-flat-button]) { display: grid; gap: 0.25rem; color: inherit; text-decoration: none; }
    span { font-size: 0.875rem; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class RecipesPage {
  protected readonly recipes = signal<RecipeSummary[] | null>(null);
  protected readonly error = signal('');
  protected readonly macros = formatMacros;

  constructor() {
    inject(Api).recipes().then(
      (all) => this.recipes.set(all),
      (e) => this.error.set(errorText(e)),
    );
  }
}
