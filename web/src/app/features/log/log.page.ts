import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-log-page',
  imports: [RouterLink],
  template: `
    <h1>Log</h1>
    <p>Meals and macros arrive in the next phase.</p>
    <p>For now, log what you eat from your <a routerLink="/inventory">inventory</a>.</p>
  `,
})
export class LogPage {}
