/** Mirrors the backend `/api/stats` contract. */

export type DayOutcome = 'None' | 'Unsolved' | 'Solved';

export interface DistributionBucket {
  readonly label: string;
  readonly min: number;
  readonly max: number | null;
  readonly count: number;
}

export interface CalendarDay {
  /** ISO date (yyyy-MM-dd). */
  readonly date: string;
  readonly outcome: DayOutcome;
}

export interface PlayerStats {
  readonly played: number;
  readonly solved: number;
  /** 0–100. */
  readonly winRate: number;
  readonly currentStreak: number;
  readonly maxStreak: number;
  /** One decimal; `null` before the first solve. */
  readonly averageQuestions: number | null;
  readonly distribution: readonly DistributionBucket[];
  /** The last 14 days, oldest first; the last one is today. */
  readonly recentDays: readonly CalendarDay[];
}

export type ComparisonPeriod = 'Today' | 'Week' | 'All';

export interface LeaderboardEntry {
  readonly rank: number;
  readonly username: string;
  /** Average questions on solved days in the period. */
  readonly score: number;
  readonly solvedDays: number;
  readonly isYou: boolean;
  /** Has donated; shown as a supporter badge. */
  readonly isSupporter: boolean;
}

export interface Comparison {
  readonly period: ComparisonPeriod;
  /** Percentage of players who needed more questions; `null` without a solve to compare. */
  readonly fasterThan: number | null;
  readonly playerCount: number;
  readonly leaderboard: readonly LeaderboardEntry[];
  /** Your own row, also when you are outside the leaderboard. */
  readonly you: LeaderboardEntry | null;
}

/** "Top 22%" from "faster than 78%"; never "Top 0%". */
export function topPercent(fasterThan: number): number {
  return Math.max(1, 100 - fasterThan);
}
