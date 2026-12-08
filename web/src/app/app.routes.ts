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
      {
        path: 'inventory/check',
        loadComponent: () => import('./features/inventory/fridge-check.page').then((m) => m.FridgeCheckPage),
      },
      {
        path: 'inventory/add',
        loadComponent: () => import('./features/inventory/add-food.page').then((m) => m.AddFoodPage),
      },
      {
        path: 'inventory/:id',
        loadComponent: () => import('./features/inventory/item-detail.page').then((m) => m.ItemDetailPage),
      },
      {
        path: 'receipts/:id',
        loadComponent: () => import('./features/receipt-review/receipt-review.page').then((m) => m.ReceiptReviewPage),
      },
      { path: 'recipes', loadComponent: () => import('./features/recipes/recipes.page').then((m) => m.RecipesPage) },
      { path: 'recipes/add', loadComponent: () => import('./features/recipes/recipe-form.page').then((m) => m.RecipeFormPage) },
      { path: 'recipes/:id', loadComponent: () => import('./features/recipes/recipe.page').then((m) => m.RecipePage) },
      { path: 'recipes/:id/edit', loadComponent: () => import('./features/recipes/recipe-form.page').then((m) => m.RecipeFormPage) },
      { path: 'log', loadComponent: () => import('./features/log/log.page').then((m) => m.LogPage) },
      { path: 'meals', loadComponent: () => import('./features/meals/meals.page').then((m) => m.MealsPage) },
      { path: 'meals/new', loadComponent: () => import('./features/meals/meal-form.page').then((m) => m.MealFormPage) },
      { path: 'meals/:id', loadComponent: () => import('./features/meals/meal-form.page').then((m) => m.MealFormPage) },
      { path: 'progress', loadComponent: () => import('./features/progress/progress.page').then((m) => m.ProgressPage) },
      { path: 'more/settings', loadComponent: () => import('./features/settings/settings.page').then((m) => m.SettingsPage) },
      { path: 'more/invites', loadComponent: () => import('./features/more/invites.page').then((m) => m.InvitesPage) },
      { path: 'more/feedback', loadComponent: () => import('./features/more/feedback.page').then((m) => m.FeedbackPage) },
      {
        path: 'more/feedback/inbox',
        loadComponent: () => import('./features/more/feedback-inbox.page').then((m) => m.FeedbackInboxPage),
      },
      { path: 'more', loadComponent: () => import('./features/more/more.page').then((m) => m.MorePage) },
    ],
  },
  { path: '**', redirectTo: 'today' },
];
