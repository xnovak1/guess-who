import { DOCUMENT, Injectable, computed, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

const STORAGE_KEY = 'guess-who.theme';

/**
 * Light or dark: follows the system until the player picks one, then remembers the choice in this
 * browser. The choice is applied as `data-theme` on <html>, which the tokens read.
 */
@Injectable({ providedIn: 'root' })
export class ThemeStore {
  private readonly document = inject(DOCUMENT);
  private readonly media = this.document.defaultView?.matchMedia?.('(prefers-color-scheme: dark)');
  private readonly systemDark = signal(this.media?.matches ?? false);
  private readonly chosen = signal<Theme | null>(readChoice(this.document));

  /** The theme on screen right now. */
  readonly theme = computed<Theme>(() => this.chosen() ?? (this.systemDark() ? 'dark' : 'light'));

  constructor() {
    this.media?.addEventListener?.('change', (event) => this.systemDark.set(event.matches));
    this.apply();
  }

  toggle(): void {
    const next: Theme = this.theme() === 'dark' ? 'light' : 'dark';
    this.chosen.set(next);
    try {
      this.document.defaultView?.localStorage.setItem(STORAGE_KEY, next);
    } catch {
      // Storage can be blocked; the choice then lasts for this page only.
    }
    this.apply();
  }

  private apply(): void {
    const chosen = this.chosen();
    if (chosen) {
      this.document.documentElement.dataset['theme'] = chosen;
    } else {
      delete this.document.documentElement.dataset['theme'];
    }
  }
}

function readChoice(document: Document): Theme | null {
  try {
    const value = document.defaultView?.localStorage.getItem(STORAGE_KEY);
    return value === 'light' || value === 'dark' ? value : null;
  } catch {
    return null;
  }
}
