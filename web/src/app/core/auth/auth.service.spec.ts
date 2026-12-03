import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthService } from './auth.service';

describe('AuthService', () => {
  let auth: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  it('login posts to /api/auth/login?useCookies=true and then loads me', async () => {
    const done = auth.login('me@example.com', 'pw');

    const login = http.expectOne('/api/auth/login?useCookies=true');
    expect(login.request.method).toBe('POST');
    expect(login.request.body).toEqual({ email: 'me@example.com', password: 'pw' });
    login.flush(null);

    await Promise.resolve();
    await vi.waitFor(() => http.expectOne('/api/auth/me').flush({ id: '1', email: 'me@example.com' }));
    await done;
    expect(auth.user()).toEqual({ id: '1', email: 'me@example.com' });
  });

  it('loadMe leaves user null when signed out', async () => {
    const done = auth.loadMe();
    http.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    await done;
    expect(auth.user()).toBeNull();
  });
});
