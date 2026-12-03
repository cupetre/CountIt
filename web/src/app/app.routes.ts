import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';
import { LoginPage } from './core/auth/login.page';
import { ShellComponent } from './shell/shell.component';

export const routes: Routes = [
  { path: 'login', component: LoginPage },
  {
    path: '',
    component: ShellComponent,
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'today' },
      { path: 'today', loadComponent: () => import('./features/today/today.page').then((m) => m.TodayPage) },
      { path: 'scan', loadComponent: () => import('./features/scan/scan.page').then((m) => m.ScanPage) },
      {
        path: 'inventory',
        loadComponent: () => import('./features/inventory/inventory.page').then((m) => m.InventoryPage),
      },
      { path: 'log', loadComponent: () => import('./features/log/log.page').then((m) => m.LogPage) },
      { path: 'more', loadComponent: () => import('./features/more/more.page').then((m) => m.MorePage) },
    ],
  },
  { path: '**', redirectTo: 'today' },
];
