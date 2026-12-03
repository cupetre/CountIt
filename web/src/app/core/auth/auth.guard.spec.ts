import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, provideRouter, RouterStateSnapshot, UrlTree } from '@angular/router';
import { authGuard } from './auth.guard';
import { AuthService } from './auth.service';

function runGuard(user: { id: string; email: string } | null) {
  TestBed.configureTestingModule({
    providers: [provideRouter([]), { provide: AuthService, useValue: { user: signal(user) } }],
  });
  return TestBed.runInInjectionContext(() =>
    authGuard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
  );
}

describe('authGuard', () => {
  it('redirects to /login when user is null', () => {
    expect((runGuard(null) as UrlTree).toString()).toBe('/login');
  });

  it('lets a signed-in user through', () => {
    expect(runGuard({ id: '1', email: 'a@b.c' })).toBe(true);
  });
});
