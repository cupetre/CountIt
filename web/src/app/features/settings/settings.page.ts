import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, errorText, isoDate, ProfileRequest } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';

type Day = ProfileRequest['trainingDays'][number];
const DAYS: [Day, string][] = [
  ['Monday', 'Mon'], ['Tuesday', 'Tue'], ['Wednesday', 'Wed'], ['Thursday', 'Thu'], ['Friday', 'Fri'], ['Saturday', 'Sat'], ['Sunday', 'Sun'],
];

@Component({
  selector: 'app-settings-page',
  imports: [FormsModule, IconComponent, MatButtonModule, RouterLink],
  template: `
    <a class="back" routerLink="/more"><app-icon name="back" /> More</a>
    <h1>Your profile</h1>
    <p class="muted">Used to work out your daily calorie and protein targets.</p>

    @if (ready()) {
    <form (ngSubmit)="save()">
      <fieldset>
        <legend>Sex</legend>
        <div class="choices">
          @for (s of sexes; track s) {
            <button type="button" [attr.aria-pressed]="p.sex === s" (click)="p.sex = s">{{ s }}</button>
          }
        </div>
      </fieldset>
      <div class="row">
        <label class="field">Date of birth <input type="date" name="birthDate" required [(ngModel)]="p.birthDate" /></label>
        <label class="field">Height (cm) <input type="number" name="heightCm" min="100" max="250" required [(ngModel)]="p.heightCm" /></label>
        <label class="field">Weight (kg) <input type="number" name="weightKg" min="25" max="400" step="0.1" [(ngModel)]="weightKg" /></label>
      </div>
      <label class="field">How active are you, apart from training?
        <select name="activity" [(ngModel)]="p.activity">
          <option value="Sedentary">Mostly sitting</option>
          <option value="Light">Lightly active</option>
          <option value="Moderate">Moderately active</option>
          <option value="Very">Very active</option>
          <option value="Extra">Hard physical work</option>
        </select>
      </label>
      <fieldset>
        <legend>Goal</legend>
        <div class="choices">
          <button type="button" [attr.aria-pressed]="p.goal === 'Cut'" (click)="p.goal = 'Cut'">Lose fat</button>
          <button type="button" [attr.aria-pressed]="p.goal === 'Maintain'" (click)="p.goal = 'Maintain'">Stay the same</button>
          <button type="button" [attr.aria-pressed]="p.goal === 'LeanBulk'" (click)="p.goal = 'LeanBulk'">Build muscle</button>
        </div>
      </fieldset>
      <fieldset>
        <legend>Training days</legend>
        <div class="choices">
          @for (d of days; track d[0]) {
            <button type="button" [attr.aria-pressed]="p.trainingDays.includes(d[0])" (click)="toggle(d[0])">{{ d[1] }}</button>
          }
        </div>
      </fieldset>
      <button mat-flat-button [disabled]="busy() || !p.birthDate || !p.heightCm">Save profile</button>
      @if (saved()) {
        <p role="status">Saved. Your targets are on the Today page.</p>
      }
      @if (error()) {
        <p class="error" role="alert">{{ error() }}</p>
      }
    </form>
    }
    <p class="muted disclaimer">General sports-nutrition starting points, not medical advice.</p>
  `,
  styles: `
    form { display: grid; gap: 1.25rem; margin-top: 1rem; }
    .row { display: grid; grid-template-columns: repeat(auto-fit, minmax(7rem, 1fr)); gap: 0.75rem; }
    .row input { width: 100%; }
    .disclaimer { margin-top: 2rem; font-size: 0.875rem; }
  `,
})
export class SettingsPage {
  private readonly api = inject(Api);
  protected readonly sexes = ['Male', 'Female'] as const;
  protected readonly days = DAYS;
  protected p: ProfileRequest = { sex: 'Male', birthDate: '', heightCm: null!, activity: 'Moderate', goal: 'Maintain', trainingDays: [] };
  protected weightKg: number | null = null;
  /** The form appears once the saved profile is in, so it can't overwrite it with blanks. */
  protected readonly ready = signal(false);
  protected readonly busy = signal(false);
  protected readonly saved = signal(false);
  protected readonly error = signal('');

  constructor() {
    this.api.profile().then(
      (profile) => {
        const { latestWeightKg, ...rest } = profile;
        this.p = rest;
        this.weightKg = latestWeightKg;
        this.ready.set(true);
      },
      (e) => {
        if (e instanceof HttpErrorResponse && e.status === 404) this.ready.set(true); // no profile yet
        else this.error.set(errorText(e));
      },
    );
  }

  protected toggle(day: Day): void {
    this.p.trainingDays = this.p.trainingDays.includes(day)
      ? this.p.trainingDays.filter((d) => d !== day)
      : DAYS.map((d) => d[0]).filter((d) => d === day || this.p.trainingDays.includes(d));
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.saveProfile({ ...this.p, heightCm: Number(this.p.heightCm) });
      if (this.weightKg) await this.api.weigh(isoDate(), Number(this.weightKg));
      this.saved.set(true);
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
