import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { isoDate } from '../../core/api/api';
import { IconComponent } from '../../shell/icon.component';
import { MealPickerComponent } from './meal-picker.component';

/** Every meal anyone added. Tap one to see or correct it, the + to add it to today. */
@Component({
  selector: 'app-meals-page',
  imports: [IconComponent, MealPickerComponent, RouterLink],
  template: `
    <a class="back" routerLink="/log"><app-icon name="back" /> Log</a>
    <h1>Meals</h1>
    <p class="muted">Meals everyone added, such as chicken curry with rice. Add one once, then anyone can log it with one tap.
      Star the ones you have often.</p>
    <app-meal-picker [date]="today" />
  `,
  styles: `p { margin: 0 0 1rem; }`,
})
export class MealsPage {
  protected readonly today = isoDate();
}
