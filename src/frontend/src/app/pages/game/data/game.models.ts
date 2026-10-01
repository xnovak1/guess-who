/** Mirrors the backend `/api/game/today` contract (camelCase JSON, enums as names). */

export type Answer = 'Yes' | 'No' | 'DontKnow' | 'Correct';

export type GameProgress = 'NotStarted' | 'InProgress' | 'Solved';

export interface Question {
  readonly number: number;
  readonly text: string;
  readonly answer: Answer;
  readonly askedAt: string;
}

export interface Solution {
  readonly name: string;
  readonly imageUrl: string;
}

export interface GameState {
  /** ISO date (yyyy-MM-dd) of the puzzle. */
  readonly date: string;
  readonly progress: GameProgress;
  /** Newest first. */
  readonly questions: readonly Question[];
  readonly questionsLeft: number;
  /** Present only once the player has guessed the person. */
  readonly solution: Solution | null;
}

export interface AskResponse {
  readonly question: Question;
  readonly state: GameState;
}

/** Longest question the backend accepts. */
export const MAX_QUESTION_LENGTH = 200;
