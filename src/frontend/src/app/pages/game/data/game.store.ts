import { computed, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  patchState,
  signalStore,
  withComputed,
  withHooks,
  withMethods,
  withState,
} from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { EMPTY, catchError, exhaustMap, forkJoin, pipe, switchMap, tap } from 'rxjs';
import { AuthStore } from '@core/auth/auth.store';
import { ApiError, toApiError } from '@core/http/api-error';
import { StatsApi } from '@core/stats/stats-api';
import { topPercent } from '@core/stats/stats.models';
import { GameApi } from './game-api';
import { GameState, MAX_QUESTION_LENGTH } from './game.models';

type LoadStatus = 'loading' | 'loaded' | 'error';

interface GameStoreState {
  readonly game: GameState | null;
  readonly loadStatus: LoadStatus;
  readonly loadError: ApiError | null;
  /** What the player is typing; kept here so it survives a failed request and clears on success. */
  readonly draft: string;
  /** The question being answered right now, shown at the top of the history. */
  readonly pendingQuestion: string | null;
  readonly askError: string | null;
  readonly revealOpen: boolean;
  /** The signed-in player's numbers for the reveal; loaded once today is solved. */
  readonly summary: SolvedSummary | null;
}

export interface SolvedSummary {
  readonly streak: number;
  /** "Top N%" among today's solvers; `null` when nobody else has solved it yet. */
  readonly top: number | null;
}

const initialState: GameStoreState = {
  game: null,
  loadStatus: 'loading',
  loadError: null,
  draft: '',
  pendingQuestion: null,
  askError: null,
  revealOpen: false,
  summary: null,
};

/** A short vibration on phones when an answer arrives; a longer pattern for the correct guess. */
function buzz(correct: boolean): void {
  if (typeof navigator !== 'undefined' && typeof navigator.vibrate === 'function') {
    navigator.vibrate(correct ? [40, 60, 40, 60, 80] : 15);
  }
}

/** Today's game: loads the player's session, asks questions and tracks the reveal. */
export const GameStore = signalStore(
  withState(initialState),
  withComputed(({ game, pendingQuestion }) => {
    const solved = computed(() => game()?.progress === 'Solved');
    return {
      solved,
      solution: computed(() => game()?.solution ?? null),
      questions: computed(() => game()?.questions ?? []),
      questionCount: computed(() => game()?.questions.length ?? 0),
      questionsLeft: computed(() => game()?.questionsLeft ?? 0),
      /** Questions a player may ask a day: those asked plus those left. */
      questionLimit: computed(() => {
        const state = game();
        return state ? state.questions.length + state.questionsLeft : 0;
      }),
      asking: computed(() => pendingQuestion() !== null),
      canAsk: computed(() => {
        const state = game();
        return state !== null && !solved() && state.questionsLeft > 0 && pendingQuestion() === null;
      }),
    };
  }),
  withMethods(
    (store, api = inject(GameApi), stats = inject(StatsApi), auth = inject(AuthStore)) => {
      // Best effort: the reveal simply leaves the numbers out when they cannot be loaded.
      const loadSummary = rxMethod<void>(
        pipe(
          switchMap(() =>
            forkJoin([stats.getMine(), stats.compare('Today')]).pipe(
              tap(([mine, today]) =>
                patchState(store, {
                  summary: {
                    streak: mine.currentStreak,
                    top: today.fasterThan === null ? null : topPercent(today.fasterThan),
                  },
                }),
              ),
              catchError(() => EMPTY),
            ),
          ),
        ),
      );

      function afterSolved(): void {
        if (store.solved() && auth.signedIn()) {
          loadSummary();
        }
      }

      const load = rxMethod<void>(
        pipe(
          tap(() => patchState(store, { loadStatus: 'loading', loadError: null, summary: null })),
          switchMap(() =>
            api.getToday().pipe(
              tap((game) => {
                patchState(store, { game, loadStatus: 'loaded' });
                afterSolved();
              }),
              catchError((error: unknown) => {
                patchState(store, { loadStatus: 'error', loadError: toApiError(error) });
                return EMPTY;
              }),
            ),
          ),
        ),
      );

      const send = rxMethod<string>(
        pipe(
          exhaustMap((text) => {
            patchState(store, { pendingQuestion: text, askError: null });
            return api.ask(text).pipe(
              tap(({ question, state }) => {
                buzz(question.answer === 'Correct');
                patchState(store, {
                  game: state,
                  draft: '',
                  pendingQuestion: null,
                  revealOpen: question.answer === 'Correct',
                });
                afterSolved();
              }),
              catchError((error: unknown) => {
                const apiError = toApiError(error);
                patchState(store, { pendingQuestion: null, askError: apiError.message });
                if (apiError.code === 'game.already_solved') {
                  // Solved in another tab: catch up with the server.
                  load();
                }
                return EMPTY;
              }),
            );
          }),
        ),
      );

      return {
        load,
        setDraft(draft: string): void {
          patchState(store, { draft: draft.slice(0, MAX_QUESTION_LENGTH), askError: null });
        },
        ask(): void {
          const text = store.draft().trim().replace(/\s+/g, ' ');
          if (!store.canAsk()) {
            return;
          }
          if (!text) {
            patchState(store, { askError: 'Type a question first.' });
            return;
          }
          send(text);
        },
        openReveal(): void {
          patchState(store, { revealOpen: store.solved() });
        },
        closeReveal(): void {
          patchState(store, { revealOpen: false });
        },
      };
    },
  ),
  withHooks({
    onInit(store) {
      store.load();
      // Signing in moves the anonymous game to the account (or picks the account's): show that one.
      inject(AuthStore)
        .sessionChanged$.pipe(takeUntilDestroyed())
        .subscribe(() => {
          store.closeReveal();
          store.load();
        });
    },
  }),
);

export type GameStore = InstanceType<typeof GameStore>;
