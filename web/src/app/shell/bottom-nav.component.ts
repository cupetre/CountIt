import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { IconComponent, IconName } from './icon.component';

@Component({
  selector: 'app-bottom-nav',
  imports: [RouterLink, RouterLinkActive, IconComponent],
  template: `
    <nav aria-label="Main">
      @for (item of items; track item.path) {
        <a [routerLink]="item.path" routerLinkActive="active" ariaCurrentWhenActive="page">
          <app-icon [name]="item.icon" />{{ item.label }}
        </a>
      }
    </nav>
  `,
  styles: `
    nav { position: fixed; inset: auto 0 0; z-index: 5; display: flex; justify-content: center;
          background: var(--mat-sys-surface-container); border-top: 1px solid var(--mat-sys-outline-variant);
          padding-bottom: env(safe-area-inset-bottom); }
    a { flex: 1; max-width: 9rem; display: grid; justify-items: center; gap: 0.125rem; padding: 0.5rem 0;
        font-size: 0.75rem; color: var(--mat-sys-on-surface-variant); text-decoration: none; }
    a.active { color: var(--mat-sys-primary); font-weight: 600; }
  `,
})
export class BottomNavComponent {
  protected readonly items: { path: string; label: string; icon: IconName }[] = [
    { path: '/today', label: 'Today', icon: 'today' },
    { path: '/scan', label: 'Scan', icon: 'scan' },
    { path: '/inventory', label: 'Inventory', icon: 'inventory' },
    { path: '/recipes', label: 'Recipes', icon: 'recipes' },
    { path: '/log', label: 'Log', icon: 'log' },
  ];
}
