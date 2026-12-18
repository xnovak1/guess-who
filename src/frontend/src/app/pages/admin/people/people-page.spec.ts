import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PersonRow } from '../data/admin.models';
import { FakeEventSource, importJob, provideFakeEventSource } from '../data/import-events.testing';
import { PeoplePage, RELOAD_AFTER_IMPORT_MS } from './people-page';

const OVERVIEW = '/api/catalog/admin/dashboard/persons';
const PERSONS = '/api/catalog/admin/persons';

function row(overrides: Partial<PersonRow>): PersonRow {
  return {
    id: 'p1',
    displayName: 'Marie Curie',
    aliases: [],
    isActive: true,
    isPlayable: false,
    hasImage: false,
    hasSummary: false,
    knowledgeFetchedAt: null,
    status: 'NotAssigned',
    lastPlayed: null,
    nextPlanned: null,
    timesPlayed: 0,
    import: null,
    ...overrides,
  };
}

const queued = row({ id: 'p1', displayName: 'Marie Curie', import: importJob({ personId: 'p1' }) });
const failed = row({
  id: 'p2',
  displayName: 'Ada Lovelace',
  knowledgeFetchedAt: '2026-12-18T10:00:00Z',
  import: importJob({
    id: 'j2',
    personId: 'p2',
    status: 'Failed',
    attempts: 1,
    error: { code: 'knowledge_summary.timeout', description: 'The summarizer timed out.' },
  }),
});
const missing = row({
  id: 'p3',
  displayName: 'Alan Turing',
  import: importJob({
    id: 'j3',
    personId: 'p3',
    status: 'Failed',
    error: { code: 'wikipedia.article_not_found', description: 'No such article.' },
  }),
});
const legacy = row({ id: 'p4', displayName: 'Grace Hopper', hasSummary: true, import: null });

describe('PeoplePage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideFakeEventSource()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function settle(fixture: { whenStable(): Promise<unknown> }) {
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }

  function flushList(items: PersonRow[]) {
    http
      .expectOne((r) => r.url === OVERVIEW)
      .flush({ items, total: items.length, page: 1, pageSize: 20 });
  }

  async function render(items = [queued, failed, missing, legacy]) {
    const fixture = TestBed.createComponent(PeoplePage);
    await settle(fixture);
    flushList(items);
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  function importCell(element: HTMLElement, name: string): HTMLElement {
    const rowElement = [...element.querySelectorAll<HTMLElement>('tbody tr')].find((r) =>
      r.textContent?.includes(name),
    )!;
    return rowElement.querySelector<HTMLElement>('.import') ?? rowElement;
  }

  it('shows each person’s latest import, with the reason and a retry for failures', async () => {
    const { element } = await render();

    expect(element.querySelector('thead')!.textContent).toContain('Import');
    expect(importCell(element, 'Marie Curie').textContent).toContain('Queued');
    const ada = importCell(element, 'Ada Lovelace');
    expect(ada.textContent).toContain('Failed');
    expect(ada.textContent).toContain('The summarizer timed out.');
    expect(ada.querySelector('button')!.getAttribute('aria-label')).toBe(
      'Retry the import of Ada Lovelace',
    );
    expect(importCell(element, 'Grace Hopper').textContent).toContain('–');
    expect(FakeEventSource.opened).toHaveLength(1);
  });

  it('updates the import status live and reloads the page once jobs finish', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      const { fixture, element } = await render();
      const source = FakeEventSource.latest;
      source.open();

      source.emitJob(importJob({ personId: 'p1', status: 'Running', attempts: 1 }));
      await fixture.whenStable();
      expect(importCell(element, 'Marie Curie').textContent).toContain('Importing…');
      http.expectNone((r) => r.url === OVERVIEW);

      source.emitJob(importJob({ personId: 'p1', status: 'Succeeded', attempts: 1 }));
      source.emitJob(importJob({ id: 'j3b', personId: 'p3', status: 'Succeeded' }));
      await fixture.whenStable();
      expect(importCell(element, 'Marie Curie').textContent).toContain('Imported');

      // Both finished jobs lead to one reload, which brings the other columns up to date.
      vi.advanceTimersByTime(RELOAD_AFTER_IMPORT_MS);
      await settle(fixture);
      flushList([row({ ...queued, isPlayable: true, import: importJob({ status: 'Succeeded' }) })]);
      await fixture.whenStable();
      http.expectNone((r) => r.url === OVERVIEW);
    } finally {
      vi.useRealTimers();
    }
  });

  it('ignores an older job arriving after a newer one', async () => {
    const { fixture, element } = await render();

    FakeEventSource.latest.emitJob(
      importJob({ id: 'old', personId: 'p1', status: 'Failed', createdAt: '2026-12-17T10:00:00Z' }),
    );
    await fixture.whenStable();

    expect(importCell(element, 'Marie Curie').textContent).toContain('Queued');
  });

  it('reloads after the event stream reconnects, not on the first connection', async () => {
    const { fixture } = await render();
    const source = FakeEventSource.latest;

    source.open();
    await settle(fixture);
    http.expectNone((r) => r.url === OVERVIEW);

    source.open();
    await settle(fixture);
    flushList([queued]);
  });

  it('retries only the summary when the article is stored, otherwise the whole import', async () => {
    const { fixture, element } = await render();

    importCell(element, 'Ada Lovelace').querySelector('button')!.click();
    http.expectOne({ method: 'POST', url: `${PERSONS}/p2/knowledge/summarize` }).flush(
      importJob({
        id: 'j4',
        personId: 'p2',
        kind: 'Summarize',
        createdAt: '2026-12-18T11:00:00Z',
      }),
    );
    await fixture.whenStable();
    expect(importCell(element, 'Ada Lovelace').textContent).toContain('Queued');

    importCell(element, 'Alan Turing').querySelector('button')!.click();
    http
      .expectOne({ method: 'POST', url: `${PERSONS}/p3/knowledge/refresh` })
      .flush(
        { code: 'person.not_found', detail: 'The person does not exist.' },
        { status: 404, statusText: 'Not Found' },
      );
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')!.textContent).toContain('Alan Turing');
  });

  it('closes the event stream when the page goes away', async () => {
    const { fixture } = await render();

    fixture.destroy();

    expect(FakeEventSource.latest.closed).toBe(true);
  });
});
