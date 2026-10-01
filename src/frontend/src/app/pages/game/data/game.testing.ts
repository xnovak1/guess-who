import { Answer, GameState, Question } from './game.models';

/** Builds game states for tests. Answers are given oldest first, as asked. */
export function gameState(
  answers: readonly [string, Answer][] = [],
  overrides: Partial<GameState> = {},
): GameState {
  const questions: Question[] = answers
    .map(([text, answer], index) => ({
      number: index + 1,
      text,
      answer,
      askedAt: `2026-10-01T08:0${index % 10}:00Z`,
    }))
    .reverse();
  const solved = answers.some(([, answer]) => answer === 'Correct');

  return {
    date: '2026-10-01',
    progress: solved ? 'Solved' : answers.length ? 'InProgress' : 'NotStarted',
    questions,
    questionsLeft: 100 - answers.length,
    solution: solved ? { name: 'Marie Curie', imageUrl: '/api/game/today/image' } : null,
    ...overrides,
  };
}
