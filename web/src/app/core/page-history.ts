import { Injectable, signal } from '@angular/core';

/** The last app page someone used before opening More, so feedback can say where a problem happened. */
@Injectable({ providedIn: 'root' })
export class PageHistory {
  readonly lastPage = signal<string | null>(null);

  visited(url: string): void {
    if (!url.startsWith('/more')) this.lastPage.set(url);
  }
}
