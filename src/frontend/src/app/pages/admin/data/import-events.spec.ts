import { TestBed } from '@angular/core/testing';
import { ImportEvent, ImportEvents, IMPORT_EVENTS_URL, isUnfinished } from './import-events';
import { FakeEventSource, importJob, provideFakeEventSource } from './import-events.testing';

describe('ImportEvents', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideFakeEventSource()] });
  });

  it('shares one connection, reports (re)connections and parses import events', () => {
    const events = TestBed.inject(ImportEvents);
    const first: ImportEvent[] = [];
    const second: ImportEvent[] = [];

    const a = events.events$.subscribe((e) => first.push(e));
    const b = events.events$.subscribe((e) => second.push(e));
    expect(FakeEventSource.opened).toHaveLength(1);
    const source = FakeEventSource.latest;
    expect(source.url).toBe(IMPORT_EVENTS_URL);

    source.open();
    const job = importJob({ status: 'Running' });
    source.emitJob(job);
    source.emit('import', 'not json');

    expect(first).toEqual([{ type: 'connected' }, { type: 'import', job }]);
    expect(second).toEqual(first);

    a.unsubscribe();
    expect(source.closed).toBe(false);
    b.unsubscribe();
    expect(source.closed).toBe(true);
  });

  it('treats queued and running jobs as unfinished', () => {
    expect(isUnfinished('Queued')).toBe(true);
    expect(isUnfinished('Running')).toBe(true);
    expect(isUnfinished('Succeeded')).toBe(false);
    expect(isUnfinished('Failed')).toBe(false);
  });
});
