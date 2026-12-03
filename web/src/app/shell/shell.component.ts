import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { BottomNavComponent } from './bottom-nav.component';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, BottomNavComponent],
  template: `<main class="page"><router-outlet /></main><app-bottom-nav />`,
})
export class ShellComponent {}
