import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { GameStore } from './game.store';
import { gameState } from './game.testing';

describe('GameStore', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), GameStore],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function createLoaded(state = gameState()) {
    const store = TestBed.inject(GameStore);
    http.expectOne('/api/game/today').flush(state);
    return store;
  }

  it("loads today's game on creation", () => {
    const store = TestBed.inject(GameStore);
    expect(store.loadStatus()).toBe('loading');

    http.expectOne('/api/game/today').flush(gameState([['Is she alive?', 'No']]));

    expect(store.loadStatus()).toBe('loaded');
    expect(store.questionCount()).toBe(1);
    expect(store.canAsk()).toBe(true);
    expect(store.solved()).toBe(false);
  });

  it('keeps the problem details when loading fails', () => {
    const store = TestBed.inject(GameStore);

    http
      .expectOne('/api/game/today')
      .flush(
        { detail: 'There is no famous person to guess today.', code: 'game.no_puzzle_today' },
        { status: 503, statusText: 'Service Unavailable' },
      );

    expect(store.loadStatus()).toBe('error');
    expect(store.loadError()).toEqual({
      status: 503,
      code: 'game.no_puzzle_today',
      message: 'There is no famous person to guess today.',
    });
  });

  it('asks the normalized draft, shows it as pending and clears it on success', () => {
    const store = createLoaded();
    store.setDraft('  Is she   alive? ');

    store.ask();

    const request = http.expectOne('/api/game/today/questions');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ text: 'Is she alive?' });
    expect(store.pendingQuestion()).toBe('Is she alive?');
    expect(store.canAsk()).toBe(false);

    const state = gameState([['Is she alive?', 'No']]);
    request.flush({ question: state.questions[0], state });

    expect(store.pendingQuestion()).toBeNull();
    expect(store.draft()).toBe('');
    expect(store.questions()[0].answer).toBe('No');
    expect(store.revealOpen()).toBe(false);
  });

  it('opens the reveal after the correct guess', () => {
    const store = createLoaded();
    store.setDraft('Is it Marie Curie?');
    store.ask();

    const state = gameState([['Is it Marie Curie?', 'Correct']]);
    http.expectOne('/api/game/today/questions').flush({ question: state.questions[0], state });

    expect(store.solved()).toBe(true);
    expect(store.revealOpen()).toBe(true);
    expect(store.solution()?.name).toBe('Marie Curie');
    expect(store.canAsk()).toBe(false);

    store.closeReveal();
    expect(store.revealOpen()).toBe(false);
    store.openReveal();
    expect(store.revealOpen()).toBe(true);
  });

  it('does not send an empty question', () => {
    const store = createLoaded();
    store.setDraft('   ');

    store.ask();

    http.expectNone('/api/game/today/questions');
    expect(store.askError()).toBe('Type a question first.');
  });

  it('ignores a second ask while the first is pending', () => {
    const store = createLoaded();
    store.setDraft('Is she alive?');
    store.ask();
    store.ask();

    expect(http.match('/api/game/today/questions')).toHaveLength(1);
  });

  it('keeps the draft and shows the message when asking fails', () => {
    const store = createLoaded();
    store.setDraft('Is she alive?');
    store.ask();

    http
      .expectOne('/api/game/today/questions')
      .flush(null, { status: 429, statusText: 'Too Many Requests' });

    expect(store.draft()).toBe('Is she alive?');
    expect(store.pendingQuestion()).toBeNull();
    expect(store.askError()).toBe('Slow down a little — too many questions in a short time.');
  });

  it('reloads when the game was solved elsewhere', () => {
    const store = createLoaded();
    store.setDraft('Is she alive?');
    store.ask();

    http
      .expectOne('/api/game/today/questions')
      .flush(
        { detail: "You have already guessed today's person.", code: 'game.already_solved' },
        { status: 409, statusText: 'Conflict' },
      );
    http.expectOne('/api/game/today').flush(gameState([['Marie Curie', 'Correct']]));

    expect(store.solved()).toBe(true);
    expect(store.revealOpen()).toBe(false);
  });

  it('caps the draft at the maximum question length', () => {
    const store = createLoaded();

    store.setDraft('a'.repeat(250));

    expect(store.draft()).toHaveLength(200);
  });
});
