import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

/** Renders a page with fake HTTP. `find` gets an element by its visible text. */
export function render<T>(component: Type<T>, inputs: Record<string, unknown> = {}) {
  TestBed.configureTestingModule({
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
  });
  const fixture = TestBed.createComponent(component);
  for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
  fixture.detectChanges();
  const el = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    // Lets promise chains that follow a flushed response finish before rendering.
    await new Promise((r) => setTimeout(r));
    await fixture.whenStable();
    fixture.detectChanges();
  };
  return {
    fixture,
    el,
    settle,
    http: TestBed.inject(HttpTestingController),
    find: (selector: string, text: string) => {
      const match = [...el.querySelectorAll<HTMLElement>(selector)].find((e) => e.textContent?.includes(text));
      if (!match) throw new Error(`No ${selector} with "${text}" in: ${el.textContent}`);
      return match;
    },
  };
}
