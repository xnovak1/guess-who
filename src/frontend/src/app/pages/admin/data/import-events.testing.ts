import { Provider } from '@angular/core';
import { ImportJob } from './admin.models';
import { EVENT_SOURCE_FACTORY, EventSourceLike } from './import-events';

/** Stands in for the browser's `EventSource`; tests open it and push events by hand. */
export class FakeEventSource implements EventSourceLike {
  /** Every source the code under test opened, newest last. */
  static readonly opened: FakeEventSource[] = [];

  onopen: ((event: Event) => void) | null = null;
  closed = false;
  private readonly listeners = new Map<string, ((event: MessageEvent<string>) => void)[]>();

  constructor(readonly url: string) {
    FakeEventSource.opened.push(this);
  }

  static get latest(): FakeEventSource {
    return FakeEventSource.opened[FakeEventSource.opened.length - 1];
  }

  static reset(): void {
    FakeEventSource.opened.length = 0;
  }

  addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
  }

  close(): void {
    this.closed = true;
  }

  /** The connection (re)opened. */
  open(): void {
    this.onopen?.(new Event('open'));
  }

  emit(type: string, data: string): void {
    for (const listener of this.listeners.get(type) ?? []) {
      listener(new MessageEvent(type, { data }));
    }
  }

  emitJob(job: ImportJob): void {
    this.emit('import', JSON.stringify(job));
  }
}

export function provideFakeEventSource(): Provider {
  FakeEventSource.reset();
  return { provide: EVENT_SOURCE_FACTORY, useValue: (url: string) => new FakeEventSource(url) };
}

export function importJob(overrides: Partial<ImportJob> = {}): ImportJob {
  return {
    id: 'j1',
    personId: 'p1',
    kind: 'Import',
    status: 'Queued',
    attempts: 0,
    error: null,
    createdAt: '2026-12-18T10:00:00Z',
    startedAt: null,
    finishedAt: null,
    ...overrides,
  };
}
