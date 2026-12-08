import { Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { PageHistory } from '../core/page-history';
import { BottomNavComponent } from './bottom-nav.component';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, BottomNavComponent],
  template: `<main class="page"><router-outlet /></main><app-bottom-nav />`,
})
export class ShellComponent {
  constructor() {
    const history = inject(PageHistory);
    inject(Router).events.pipe(filter((e) => e instanceof NavigationEnd), takeUntilDestroyed())
      .subscribe((e) => history.visited(e.urlAfterRedirects));
  }
}
