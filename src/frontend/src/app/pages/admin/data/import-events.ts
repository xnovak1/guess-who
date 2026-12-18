import { Injectable, InjectionToken, inject } from '@angular/core';
import { Observable, share } from 'rxjs';
import { IMPORT_JOBS } from './admin-api';
import { ImportJob, ImportJobStatus } from './admin.models';

/** What the import status stream tells its listeners. */
export type ImportEvent =
  /** The stream is (again) connected; changes made while it was away were missed, so reload. */
  | { readonly type: 'connected' }
  /** An import job was queued, started or finished. */
  | { readonly type: 'import'; readonly job: ImportJob };

/** The minimal `EventSource` the stream needs; a seam for tests, where jsdom has none. */
export interface EventSourceLike {
  onopen: ((event: Event) => void) | null;
  addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void;
  close(): void;
}

export const EVENT_SOURCE_FACTORY = new InjectionToken<(url: string) => EventSourceLike>(
  'EVENT_SOURCE_FACTORY',
  { providedIn: 'root', factory: () => (url: string) => new EventSource(url) },
);

export const IMPORT_EVENTS_URL = `${IMPORT_JOBS}/events`;

/** A job that will change again: the page should keep showing progress for it. */
export function isUnfinished(status: ImportJobStatus): boolean {
  return status === 'Queued' || status === 'Running';
}

/**
 * The live import status of the catalog, read from the backend's server-sent events. Every subscriber shares one
 * connection, opened with the first subscription and closed with the last. The browser reconnects by itself
 * after a dropped connection, and each reconnection is reported as `connected`.
 */
@Injectable({ providedIn: 'root' })
export class ImportEvents {
  private readonly createSource = inject(EVENT_SOURCE_FACTORY);

  readonly events$: Observable<ImportEvent> = new Observable<ImportEvent>((subscriber) => {
    const source = this.createSource(IMPORT_EVENTS_URL);
    source.onopen = () => subscriber.next({ type: 'connected' });
    source.addEventListener('import', (event) => {
      try {
        subscriber.next({ type: 'import', job: JSON.parse(event.data) as ImportJob });
      } catch {
        // A malformed event is skipped; the next reload shows the truth.
      }
    });
    return () => source.close();
  }).pipe(share());
}
