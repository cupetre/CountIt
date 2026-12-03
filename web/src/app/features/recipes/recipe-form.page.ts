import { Component, inject, input, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { Api, errorText, RecipeDraft } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';

const lines = (text: string) => text.split('\n').map((l) => l.trim()).filter(Boolean);

/** Adds a recipe, or edits one when there is an id. */
@Component({
  selector: 'app-recipe-form-page',
  imports: [FormsModule, IconComponent, MatButtonModule, MatProgressBarModule, RouterLink],
  template: `
    <a class="back" [routerLink]="id() ? ['/recipes', id()] : '/recipes'"><app-icon name="back" /> Back</a>
    <h1>{{ id() ? 'Edit recipe' : 'Add recipe' }}</h1>

    @if (!id()) {
      <section>
        <label class="field">
          Paste a link, a TikTok caption or any recipe text
          <textarea name="source" rows="3" [(ngModel)]="source"></textarea>
        </label>
        <div class="actions">
          <button mat-flat-button type="button" [disabled]="!source().trim() || busy()" (click)="readSource()">Fill in</button>
          <label class="upload" [class.busy]="busy()">
            Use a screenshot
            <input type="file" accept="image/*,application/pdf" [disabled]="busy()" (change)="readPhoto($event)" />
          </label>
        </div>
        @if (busy()) {
          <mat-progress-bar mode="indeterminate" aria-label="Reading recipe" />
        }
      </section>
      <p class="muted">Or type it in yourself:</p>
    }
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    }

    <form (ngSubmit)="save()">
      <label class="field">Name <input type="text" name="title" maxlength="200" required [(ngModel)]="title" /></label>
      <div class="numbers">
        <label class="field">Serves
          <input type="number" name="servings" min="1" max="100" inputmode="numeric" required [(ngModel)]="servings" /></label>
        <label class="field">Minutes
          <input type="number" name="minutes" min="0" inputmode="numeric" [(ngModel)]="minutes" /></label>
      </div>
      <label class="field">
        Ingredients, one per line
        <textarea name="ingredients" rows="8" required placeholder="500 g chicken breast" [(ngModel)]="ingredients"></textarea>
      </label>
      <label class="field">
        Steps, one per line
        <textarea name="steps" rows="8" [(ngModel)]="steps"></textarea>
      </label>
      <button mat-flat-button [disabled]="!title().trim() || !ingredients().trim() || !servings() || busy()">Save recipe</button>
    </form>
  `,
  styles: `
    section { display: grid; gap: 0.75rem; margin: 1rem 0; padding: 1rem; border-radius: 1rem; background: var(--mat-sys-surface-container); }
    form { display: grid; gap: 1.25rem; margin-top: 1rem; }
    .field:has(textarea), .field:has([name='title']) { justify-items: stretch; }
    .numbers { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .numbers input { width: 100%; }
    .actions { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem; }
    .upload { position: relative; padding: 0.5rem 0.75rem; color: var(--mat-sys-primary); font-weight: 600; cursor: pointer; }
    .upload.busy { opacity: 0.5; }
    .upload:focus-within { outline: 2px solid currentColor; border-radius: 0.5rem; }
    .upload input { position: absolute; width: 1px; height: 1px; opacity: 0; }
  `,
})
export class RecipeFormPage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly id = input<string>();

  protected readonly source = signal('');
  protected readonly title = signal('');
  protected readonly servings = signal<number | null>(1);
  protected readonly minutes = signal<number | null>(null);
  protected readonly ingredients = signal('');
  protected readonly steps = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  private sourceUrl: string | null = null;

  ngOnInit(): void {
    const id = this.id();
    if (id)
      void this.run(async () => {
        const recipe = await this.api.recipe(id);
        this.fill({ ...recipe, ingredients: recipe.ingredients.map((i) => i.text) });
      });
  }

  protected readSource(): Promise<void> {
    const text = this.source().trim();
    const isLink = /^https?:\/\/\S+$/i.test(text);
    return this.run(async () => this.fill(await (isLink ? this.api.readRecipeLink(text) : this.api.readRecipeText(text))));
  }

  protected async readPhoto(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (file) await this.run(async () => this.fill(await this.api.readRecipePhoto(file)));
    input.value = '';
  }

  protected save(): Promise<void> {
    return this.run(async () => {
      const id = this.id();
      await this.api.saveRecipe(id, {
        title: this.title().trim(),
        servings: this.servings(),
        minutes: this.minutes(),
        ingredients: lines(this.ingredients()),
        steps: lines(this.steps()),
        sourceUrl: this.sourceUrl,
      });
      await this.router.navigateByUrl(id ? `/recipes/${id}` : '/recipes');
    });
  }

  private fill(recipe: RecipeDraft): void {
    this.title.set(recipe.title);
    this.servings.set(recipe.servings);
    this.minutes.set(recipe.minutes);
    this.ingredients.set(recipe.ingredients.join('\n'));
    this.steps.set(recipe.steps.join('\n'));
    this.sourceUrl = recipe.sourceUrl ?? null;
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await action();
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
