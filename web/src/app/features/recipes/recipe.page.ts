import { Component, inject, input, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Api, errorText, Recipe } from '../../core/api/api';
import { formatMacros } from '../../core/format';
import { IconComponent } from '../../shell/icon.component';

@Component({
  selector: 'app-recipe-page',
  imports: [IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/recipes"><app-icon name="back" /> Recipes</a>
    @if (recipe(); as r) {
      <h1>{{ r.title }}</h1>
      <p class="muted">Serves {{ r.servings }}{{ r.minutes ? ' · ' + r.minutes + ' min' : '' }}</p>
      <p>{{ macros(r.perServing) }} per serving</p>
      @if (r.perServing.incomplete) {
        <p class="muted">Some ingredients aren't counted, because Pantry doesn't know them.</p>
      }

      <h2>Ingredients</h2>
      <ul class="ingredients">
        @for (i of r.ingredients; track $index) {
          <li>
            <span>{{ i.text }}</span>
            <small [class.home]="i.atHome">{{ i.atHome ? 'At home' : 'Missing' }}</small>
          </li>
        }
      </ul>

      @if (r.steps.length) {
        <h2>Steps</h2>
        <ol>
          @for (s of r.steps; track $index) {
            <li>{{ s }}</li>
          }
        </ol>
      }
      @if (r.sourceUrl) {
        <p><a [href]="r.sourceUrl" target="_blank" rel="noopener">Open the original</a></p>
      }
      <div class="actions">
        <a mat-stroked-button [routerLink]="['/recipes', r.id, 'edit']">Edit</a>
        @if (deleting()) {
          <button mat-flat-button (click)="remove()">Yes, delete</button>
          <button mat-button (click)="deleting.set(false)">Keep it</button>
        } @else {
          <button mat-button (click)="deleting.set(true)">Delete</button>
        }
      </div>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    .ingredients { list-style: none; margin: 0; padding: 0; }
    .ingredients li { display: flex; justify-content: space-between; gap: 1rem; padding: 0.625rem 0;
                      border-top: 1px solid var(--mat-sys-outline-variant); }
    small { flex: none; color: var(--mat-sys-on-surface-variant); }
    small.home { color: var(--mat-sys-primary); font-weight: 600; }
    ol { margin: 0; padding-left: 1.5rem; }
    ol li { margin-bottom: 0.75rem; line-height: 1.5; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; margin-top: 2rem; }
  `,
})
export class RecipePage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly id = input.required<string>();

  protected readonly recipe = signal<Recipe | null>(null);
  protected readonly deleting = signal(false);
  protected readonly error = signal('');
  protected readonly macros = formatMacros;

  async ngOnInit(): Promise<void> {
    try {
      this.recipe.set(await this.api.recipe(this.id()));
    } catch (e) {
      this.error.set(errorText(e));
    }
  }

  protected async remove(): Promise<void> {
    try {
      await this.api.deleteRecipe(this.id());
      await this.router.navigateByUrl('/recipes');
    } catch (e) {
      this.error.set(errorText(e));
    }
  }
}
