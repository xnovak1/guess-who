import { DOCUMENT, Injectable, inject } from '@angular/core';

/** Leaves the app for another site (e.g. a hosted payment page). A seam for tests, where jsdom cannot navigate. */
@Injectable({ providedIn: 'root' })
export class ExternalNavigation {
  private readonly document = inject(DOCUMENT);

  go(url: string): void {
    this.document.location.assign(url);
  }
}
