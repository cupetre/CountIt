import { HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface User {
  id: string;
  email: string;
  isOwner: boolean;
  /** The day the account was made, as yyyy-mm-dd. */
  since: string;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly _user = signal<User | null>(null);
  readonly user = this._user.asReadonly();

  async login(email: string, password: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/login?useCookies=true', { email, password }));
    await this.loadMe();
  }

  /** Only for the owner and invited emails. */
  async register(email: string, password: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/register', { email, password }));
    await this.login(email, password);
  }

  async logout(): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/logout', null));
    this._user.set(null);
  }

  async loadMe(): Promise<void> {
    try {
      this._user.set(await firstValueFrom(this.http.get<User>('/api/auth/me')));
    } catch {
      this._user.set(null);
    }
  }

  sessionEnded(): void {
    this._user.set(null);
  }
}
