import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { BillingStore } from '@core/billing/billing.store';
import { gameState } from '../data/game.testing';
import { GamePage } from './game-page';

describe('GamePage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(state = gameState()) {
    const fixture = TestBed.createComponent(GamePage);
    fixture.detectChanges();
    http.expectOne('/api/game/today').flush(state);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element };
  }

  function type(element: HTMLElement, text: string) {
    const input = element.querySelector<HTMLInputElement>('app-question-input input')!;
    input.value = text;
    input.dispatchEvent(new Event('input'));
  }

  function submit(element: HTMLElement) {
    element
      .querySelector('app-question-input form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
  }

  /** The reveal asks whether donations are on, to show its "support" link. */
  async function answerDonationOptions(
    fixture: { whenStable(): Promise<unknown> },
    enabled = false,
  ) {
    http.expectOne('/api/billing/options').flush({
      enabled,
      provider: 'fake',
      currency: 'eur',
      presetsMinor: [100, 300, 500],
      minMinor: 100,
      maxMinor: 10000,
    });
    await TestBed.inject(BillingStore).loadOptions();
    await fixture.whenStable();
  }

  function rows(element: HTMLElement) {
    return [...element.querySelectorAll('app-question-history li')].map((li) => [
      li.querySelector('.text')?.textContent?.trim(),
      li.querySelector('app-answer-badge')?.textContent?.trim(),
    ]);
  }

  it('shows the hidden person, the question input and the history, newest first', async () => {
    const { element } = await render(
      gameState([
        ['Is this person alive?', 'Yes'],
        ['Born before 1970?', 'DontKnow'],
        ['Are they an actor?', 'Yes'],
        ['Is it Einstein?', 'No'],
      ]),
    );

    expect(element.querySelector('app-avatar .mystery')).not.toBeNull();
    expect(element.querySelector('h1')?.textContent).toContain("Who is today's famous person?");
    expect(element.querySelector('.rules')).toBeNull();
    expect(element.querySelector('app-question-input input')).not.toBeNull();
    expect(element.querySelector('app-question-history .count')?.textContent?.trim()).toBe(
      '4 questions',
    );
    expect(rows(element)).toEqual([
      ['Is it Einstein?', 'No'],
      ['Are they an actor?', 'Yes'],
      ['Born before 1970?', "Don't know"],
      ['Is this person alive?', 'Yes'],
    ]);
  });

  it('explains the rules instead of an empty history before the first question', async () => {
    const { fixture, element } = await render();

    expect(element.querySelector('.rules app-how-to-play')?.textContent).toContain(
      'Up to 100 questions.',
    );
    expect(element.querySelector('app-question-history')).toBeNull();
    expect(element.querySelector('.inline-link')).toBeNull();

    type(element, 'Is she a scientist?');
    submit(element);
    await fixture.whenStable();

    expect(element.querySelector('.rules')).toBeNull();
    expect(rows(element)).toEqual([['Is she a scientist?', 'Waiting for the answer']]);
    http.expectOne('/api/game/today/questions');
  });

  it('asks a starter question with one tap', async () => {
    const { fixture, element } = await render();

    const chip = element.querySelector<HTMLButtonElement>('app-starter-questions .chip')!;
    chip.click();
    await fixture.whenStable();

    expect(rows(element)).toEqual([[chip.textContent?.trim(), 'Waiting for the answer']]);
    expect(element.querySelector('app-avatar')?.classList).toContain('thinking');
    expect(http.expectOne('/api/game/today/questions').request.body).toEqual({
      text: chip.textContent?.trim(),
    });
  });

  it('shows how many questions are used and left', async () => {
    const { element } = await render(gameState([['Is she alive?', 'No']]));

    expect(element.querySelector('app-progress-meter .used')?.textContent?.trim()).toBe(
      'Question 2 of 100',
    );
    expect(element.querySelector('app-progress-meter .left')?.textContent?.trim()).toBe('99 left');
    expect(element.querySelector('app-starter-questions')).toBeNull();
  });

  it('ends the day with a countdown once the questions run out', async () => {
    const { element } = await render(gameState([['Is she alive?', 'No']], { questionsLeft: 0 }));

    expect(element.querySelector('app-question-input')).toBeNull();
    expect(element.querySelector('.ended-title')?.textContent?.trim()).toBe('Out of questions');
    expect(element.querySelector('.ended [role="timer"]')?.textContent).toMatch(/^\d\d:\d\d:\d\d$/);
  });

  it('reopens the rules from the "How to play" link once the game is under way', async () => {
    const { fixture, element } = await render(gameState([['Is she alive?', 'No']]));
    const dialog = element.querySelector('dialog')!;
    expect(dialog.hasAttribute('open')).toBe(false);

    element.querySelector<HTMLButtonElement>('.inline-link')!.click();
    await fixture.whenStable();
    expect(dialog.hasAttribute('open')).toBe(true);
    expect(dialog.textContent).toContain('Guess by asking for a name.');

    dialog.querySelector<HTMLButtonElement>('.rules-dialog .secondary')!.click();
    await fixture.whenStable();
    expect(dialog.hasAttribute('open')).toBe(false);
  });

  it('asks on submit, shows the pending question, then the answer', async () => {
    const { fixture, element } = await render();

    type(element, 'Is she a scientist?');
    submit(element);
    await fixture.whenStable();

    expect(rows(element)).toEqual([['Is she a scientist?', 'Waiting for the answer']]);
    expect(element.querySelector<HTMLButtonElement>('.ask')!.disabled).toBe(true);

    const state = gameState([['Is she a scientist?', 'Yes']]);
    http.expectOne('/api/game/today/questions').flush({ question: state.questions[0], state });
    await fixture.whenStable();

    expect(rows(element)).toEqual([['Is she a scientist?', 'Yes']]);
    expect(element.querySelector<HTMLInputElement>('app-question-input input')!.value).toBe('');
  });

  it('shows why a question was rejected', async () => {
    const { fixture, element } = await render();

    type(element, 'Is she a scientist?');
    submit(element);
    http.expectOne('/api/game/today/questions').flush(
      { detail: 'Questions can be at most 200 characters long.', code: 'game.question_too_long' },
      {
        status: 400,
        statusText: 'Bad Request',
      },
    );
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent?.trim()).toBe(
      'Questions can be at most 200 characters long.',
    );
  });

  it('reveals the person after the correct guess and switches to the solved state', async () => {
    const { fixture, element } = await render(gameState([['Is she alive?', 'No']]));

    type(element, 'Is it Marie Curie?');
    submit(element);
    const state = gameState([
      ['Is she alive?', 'No'],
      ['Is it Marie Curie?', 'Correct'],
    ]);
    http.expectOne('/api/game/today/questions').flush({ question: state.questions[0], state });
    await fixture.whenStable();

    await answerDonationOptions(fixture, true);

    const dialog = element.querySelector('app-reveal-modal dialog') as HTMLDialogElement;
    expect(dialog.open).toBe(true);
    expect(dialog.querySelector('.name')?.textContent?.trim()).toBe('Marie Curie');
    expect(dialog.querySelector('a.support')?.getAttribute('href')).toBe('/support');
    expect(dialog.querySelector('.photo')?.getAttribute('src')).toBe('/api/game/today/image');
    expect(dialog.querySelector('.stat')?.textContent).toContain('2');

    expect(element.querySelector('app-question-input')).toBeNull();
    expect(element.querySelector('app-avatar img')?.getAttribute('alt')).toBe('Marie Curie');
    expect(element.querySelector('.solved .caption')?.textContent?.trim()).toBe(
      'Solved in 2 questions',
    );
    expect(rows(element)[0]).toEqual(['Is it Marie Curie?', 'Correct']);

    dialog.querySelector<HTMLButtonElement>('.close')!.click();
    await fixture.whenStable();
    expect(dialog.open).toBe(false);

    element.querySelector<HTMLButtonElement>('.text-link')!.click();
    await fixture.whenStable();
    expect(dialog.open).toBe(true);
  });

  it('does not open the reveal when loading an already solved game', async () => {
    const { element } = await render(gameState([['Marie Curie', 'Correct']]));

    expect((element.querySelector('app-reveal-modal dialog') as HTMLDialogElement).open).toBe(
      false,
    );
    expect(element.querySelector('.secondary')?.textContent?.trim()).toBe('Sign up to track stats');
  });

  it('invites anonymous winners to sign up, from the page and from the reveal', async () => {
    const { fixture, element } = await render(gameState([['Marie Curie', 'Correct']]));
    const auth = TestBed.inject(AuthStore);

    element.querySelector<HTMLButtonElement>('.secondary')!.click();
    expect(auth.dialog()).toBe('signup');

    auth.closeDialog();
    element.querySelector<HTMLButtonElement>('.text-link')!.click();
    await fixture.whenStable();
    await answerDonationOptions(fixture);
    const dialog = element.querySelector('app-reveal-modal dialog') as HTMLDialogElement;
    expect(dialog.querySelector('a.support')).toBeNull();
    dialog.querySelector<HTMLButtonElement>('.ghost')!.click();
    await fixture.whenStable();

    expect(auth.dialog()).toBe('signup');
    expect(dialog.open).toBe(false);
  });

  it('shows the account game after signing in', async () => {
    const { fixture, element } = await render(gameState([['Is she alive?', 'No']]));
    const auth = TestBed.inject(AuthStore);

    const signedIn = auth.login({ username: 'jane_doe', password: 'secret123' });
    http
      .expectOne('/api/auth/login')
      .flush({ user: { id: '1', username: 'jane_doe', roles: ['User'] } });
    await signedIn;
    http.expectOne('/api/game/today').flush(gameState([['Marie Curie', 'Correct']]));
    http.expectOne('/api/stats/me').flush({ currentStreak: 5 });
    http.expectOne('/api/stats/compare?period=today').flush({ fasterThan: 78 });
    await fixture.whenStable();

    const statsLink = element.querySelector('a.secondary');
    expect(statsLink?.textContent?.trim()).toBe('See your stats');
    expect(statsLink?.getAttribute('href')).toBe('/account/stats');

    element.querySelector<HTMLButtonElement>('.text-link')!.click();
    await fixture.whenStable();
    await answerDonationOptions(fixture);
    const stats = [...element.querySelectorAll('app-reveal-modal .stat')].map((s) => [
      s.querySelector('.value')?.textContent?.trim(),
      s.querySelector('.label')?.textContent?.trim(),
    ]);
    expect(stats).toEqual([
      ['1', 'question'],
      ['5', 'day streak'],
      ['Top 22%', 'today'],
    ]);
  });

  it('explains when there is no puzzle today', async () => {
    const fixture = TestBed.createComponent(GamePage);
    fixture.detectChanges();
    http
      .expectOne('/api/game/today')
      .flush(
        { detail: 'nope', code: 'game.no_puzzle_today' },
        { status: 503, statusText: 'Service Unavailable' },
      );
    await fixture.whenStable();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain(
      'no famous person to guess today',
    );
  });

  it('offers a retry when loading fails', async () => {
    const fixture = TestBed.createComponent(GamePage);
    fixture.detectChanges();
    http.expectOne('/api/game/today').error(new ProgressEvent('error'));
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('[role="alert"]')?.textContent).toContain(
      "Can't reach the server",
    );
    element.querySelector<HTMLButtonElement>('.secondary')!.click();

    http.expectOne('/api/game/today').flush(gameState());
    await fixture.whenStable();
    expect(element.querySelector('app-question-input')).not.toBeNull();
  });
});
