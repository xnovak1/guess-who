import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { GameDayRow, PersonRow } from '../data/admin.models';
import { GamesPage } from './games-page';

const GAMES = '/api/catalog/admin/dashboard/games';
const PERSONS = '/api/catalog/admin/dashboard/persons';

const days: GameDayRow[] = [
  {
    date: '2026-10-03',
    state: 'Today',
    personId: 'p1',
    personName: 'Marie Curie',
    players: 12,
    solved: 9,
    solveRate: 75,
    averageQuestions: 7.2,
  },
  {
    date: '2026-10-04',
    state: 'Upcoming',
    personId: null,
    personName: null,
    players: 0,
    solved: 0,
    solveRate: null,
    averageQuestions: null,
  },
];

const candidate: PersonRow = {
  id: 'p2',
  displayName: 'Ada Lovelace',
  aliases: [],
  isActive: true,
  isPlayable: true,
  hasImage: true,
  hasSummary: true,
  knowledgeFetchedAt: '2026-09-30T10:00:00Z',
  status: 'NotAssigned',
  lastPlayed: null,
  nextPlanned: null,
  timesPlayed: 0,
  import: null,
};

describe('GamesPage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function settle(fixture: { whenStable(): Promise<unknown> }) {
    // Render first, then let list requests (started after a zero-delay timer) go out.
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }

  async function render() {
    const fixture = TestBed.createComponent(GamesPage);
    await settle(fixture);
    http.expectOne((r) => r.url === GAMES).flush({ items: days, total: 31, page: 1, pageSize: 20 });
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('lists the days with today highlighted', async () => {
    const { element } = await render();

    const rows = element.querySelectorAll('tbody tr');
    expect(rows).toHaveLength(2);
    expect(rows[0].classList).toContain('highlight');
    expect(rows[0].textContent).toContain('Marie Curie');
    expect(rows[0].textContent).toContain('75%');
    expect(rows[1].textContent).toContain('Picked automatically');
    expect(element.querySelector('.range')?.textContent?.trim()).toBe('1–2 of 31');
  });

  it('sorts on the server when a header is clicked', async () => {
    const { fixture, element } = await render();

    const players = [...element.querySelectorAll<HTMLButtonElement>('th .sort')].find((b) =>
      b.textContent?.includes('Players'),
    )!;
    players.click();
    await settle(fixture);

    const request = http.expectOne((r) => r.url === GAMES);
    expect(request.request.params.get('sort')).toBe('players');
    expect(request.request.params.get('desc')).toBe('false');
    request.flush({ items: days, total: 31, page: 1, pageSize: 20 });
    await fixture.whenStable();
    expect(players.closest('th')?.getAttribute('aria-sort')).toBe('ascending');
  });

  it('asks for past days when the toggle is on', async () => {
    const { fixture, element } = await render();

    element.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle(fixture);

    const request = http.expectOne((r) => r.url === GAMES);
    expect(request.request.params.get('includePast')).toBe('true');
    request.flush({ items: days, total: 40, page: 1, pageSize: 20 });
  });

  it('schedules a person for an upcoming day and reloads', async () => {
    const { fixture, element } = await render();

    const buttons = element.querySelectorAll<HTMLButtonElement>('td .button');
    expect(buttons).toHaveLength(1);
    buttons[0].click();
    await settle(fixture);

    const candidates = http.expectOne((r) => r.url === PERSONS);
    expect(candidates.request.params.get('playable')).toBe('true');
    candidates.flush({ items: [candidate], total: 1, page: 1, pageSize: 8 });
    await fixture.whenStable();

    element.querySelector<HTMLInputElement>('input[type="radio"]')!.click();
    await fixture.whenStable();
    element.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle(fixture);

    const put = http.expectOne('/api/catalog/admin/puzzles/2026-10-04');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ personId: 'p2' });
    put.flush(null, { status: 204, statusText: 'No Content' });
    await settle(fixture);

    http.expectOne((r) => r.url === GAMES).flush({ items: days, total: 31, page: 1, pageSize: 20 });
    await fixture.whenStable();
    expect(element.querySelector('app-schedule-dialog')).toBeNull();
  });
});
