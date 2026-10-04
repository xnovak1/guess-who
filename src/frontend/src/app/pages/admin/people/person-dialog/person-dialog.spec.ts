import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PersonChangeResult, PersonDetails } from '../../data/admin.models';
import { PersonDialog } from './person-dialog';

const PERSONS = '/api/catalog/admin/persons';

const prince: PersonDetails = {
  id: 'p1',
  displayName: 'Prince',
  aliases: ['Prince Rogers Nelson'],
  wikipediaLanguage: 'en',
  wikipediaTitle: 'Prince_(musician)',
  wikipediaUrl: 'https://en.wikipedia.org/wiki/Prince_(musician)',
  isActive: false,
  isPlayable: false,
  hasImage: true,
  knowledge: { revisionId: 7, length: 48210, fetchedAt: '2026-10-03T10:00:00Z' },
  summary: { revisionId: 7, length: 2150, createdAt: '2026-10-03T10:01:00Z' },
};

describe('PersonDialog', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function type(root: HTMLElement, name: string, value: string): void {
    const input = root.querySelector<HTMLInputElement>(`input[name="${name}"]`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  function button(root: HTMLElement, text: string): HTMLButtonElement {
    return [...root.querySelectorAll('button')].find((b) => b.textContent?.trim() === text)!;
  }

  it('adds a person from a pasted link with extra accepted names', async () => {
    const fixture = TestBed.createComponent(PersonDialog);
    const saved = vi.fn();
    fixture.componentInstance.saved.subscribe(saved);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    expect(button(root, 'Add person').disabled).toBe(true);
    type(root, 'url', 'https://en.wikipedia.org/wiki/Prince_(musician)');
    type(root, 'newAlias', 'Prince Rogers Nelson');
    await fixture.whenStable();
    button(root, 'Add').click();
    await fixture.whenStable();

    expect(root.querySelector('input[name="displayName"]')!.getAttribute('placeholder')).toBe(
      'Prince',
    );
    expect(root.querySelector('.chip')!.textContent).toContain('Prince Rogers Nelson');

    button(root, 'Add person').click();
    const request = http.expectOne(`${PERSONS}/from-wikipedia`);
    expect(request.request.body).toEqual({
      wikipediaUrl: 'https://en.wikipedia.org/wiki/Prince_(musician)',
      displayName: null,
      aliases: ['Prince Rogers Nelson'],
    });
    const result: PersonChangeResult = {
      person: prince,
      import: {
        revisionId: 7,
        length: 48210,
        imageImported: true,
        exceedsRecommendedLength: false,
        summaryLength: 2150,
        summaryError: null,
      },
      importError: null,
    };
    request.flush(result);
    await fixture.whenStable();

    expect(root.querySelector('h2')!.textContent).toContain('Prince added');
    expect(root.textContent).toContain('48,210');
    expect(root.textContent).toContain('2,150');
    expect(button(root, 'Retry summary')).toBeUndefined();
    button(root, 'Done').click();
    expect(saved).toHaveBeenCalled();
  });

  it('reports a failed summary and retries it', async () => {
    const fixture = TestBed.createComponent(PersonDialog);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    type(root, 'url', 'https://en.wikipedia.org/wiki/Prince_(musician)');
    await fixture.whenStable();
    button(root, 'Add person').click();
    http.expectOne(`${PERSONS}/from-wikipedia`).flush({
      person: { ...prince, summary: null },
      import: {
        revisionId: 7,
        length: 48210,
        imageImported: true,
        exceedsRecommendedLength: false,
        summaryLength: null,
        summaryError: {
          code: 'knowledge_summary.timeout',
          description: 'The summarizer model did not respond in time.',
        },
      },
      importError: null,
    } satisfies PersonChangeResult);
    await fixture.whenStable();

    expect(root.textContent).toContain('The summarizer model did not respond in time.');
    button(root, 'Retry summary').click();
    http
      .expectOne({ method: 'POST', url: `${PERSONS}/p1/knowledge/summarize` })
      .flush({ revisionId: 7, length: 1999 });
    await fixture.whenStable();

    expect(root.textContent).toContain('1,999');
    expect(button(root, 'Retry summary')).toBeUndefined();
  });

  it('flags text that is not an article link', async () => {
    const fixture = TestBed.createComponent(PersonDialog);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    type(root, 'url', 'https://example.com/wiki/Prince');
    await fixture.whenStable();

    expect(root.querySelector('.hint.bad')).not.toBeNull();
    expect(button(root, 'Add person').disabled).toBe(true);
  });

  it('edits the accepted names of a person and keeps the article and activity', async () => {
    const fixture = TestBed.createComponent(PersonDialog);
    fixture.componentRef.setInput('personId', 'p1');
    const saved = vi.fn();
    fixture.componentInstance.saved.subscribe(saved);
    fixture.detectChanges();
    http.expectOne(`${PERSONS}/p1`).flush(prince);
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    root.querySelector<HTMLButtonElement>('[aria-label="Remove Prince Rogers Nelson"]')!.click();
    type(root, 'newAlias', 'The Artist');
    await fixture.whenStable();
    button(root, 'Save').click();

    const request = http.expectOne({ method: 'PUT', url: `${PERSONS}/p1` });
    expect(request.request.body).toEqual({
      displayName: 'Prince',
      aliases: ['The Artist'],
      wikipediaLanguage: 'en',
      wikipediaTitle: 'Prince_(musician)',
      isActive: false,
    });
    request.flush({ person: prince, import: null, importError: null });
    await fixture.whenStable();
    expect(saved).toHaveBeenCalled();
  });

  async function renderEdit(scheduled = false) {
    const fixture = TestBed.createComponent(PersonDialog);
    fixture.componentRef.setInput('personId', 'p1');
    fixture.componentRef.setInput('scheduled', scheduled);
    const deleted = vi.fn();
    fixture.componentInstance.deleted.subscribe(deleted);
    fixture.detectChanges();
    http.expectOne(`${PERSONS}/p1`).flush(prince);
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
    return { fixture, root: fixture.nativeElement as HTMLElement, deleted };
  }

  it('deletes a person after confirming', async () => {
    const { fixture, root, deleted } = await renderEdit();

    button(root, 'Delete…').click();
    await fixture.whenStable();
    expect(root.querySelector('h2')!.textContent).toContain('Delete Prince?');
    http.expectNone({ method: 'DELETE' });

    button(root, 'Delete person').click();
    http.expectOne({ method: 'DELETE', url: `${PERSONS}/p1` }).flush(null);
    await fixture.whenStable();
    expect(deleted).toHaveBeenCalled();
  });

  it('goes back to the form when the deletion is not confirmed', async () => {
    const { fixture, root, deleted } = await renderEdit();

    button(root, 'Delete…').click();
    await fixture.whenStable();
    button(root, 'Keep').click();
    await fixture.whenStable();

    expect(root.querySelector('input[name="displayName"]')).not.toBeNull();
    expect(deleted).not.toHaveBeenCalled();
  });

  it('shows why the backend refused to delete', async () => {
    const { fixture, root, deleted } = await renderEdit();

    button(root, 'Delete…').click();
    await fixture.whenStable();
    button(root, 'Delete person').click();
    http
      .expectOne({ method: 'DELETE', url: `${PERSONS}/p1` })
      .flush(
        { code: 'person.used_in_puzzles', detail: 'The person has been scheduled.' },
        { status: 409, statusText: 'Conflict' },
      );
    await fixture.whenStable();

    expect(root.querySelector('[role="alert"]')!.textContent).toContain('has been scheduled');
    expect(deleted).not.toHaveBeenCalled();
  });

  it('does not offer deleting people who were scheduled, but lets them be deactivated', async () => {
    const { fixture, root } = await renderEdit(true);

    expect(button(root, 'Delete…').disabled).toBe(true);
    expect(root.querySelector('#delete-hint')).not.toBeNull();

    const active = root.querySelector<HTMLInputElement>('input[name="isActive"]')!;
    expect(active.checked).toBe(false);
    active.checked = true;
    active.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    button(root, 'Save').click();

    const request = http.expectOne({ method: 'PUT', url: `${PERSONS}/p1` });
    expect(request.request.body.isActive).toBe(true);
    request.flush({ person: prince, import: null, importError: null });
  });
});
