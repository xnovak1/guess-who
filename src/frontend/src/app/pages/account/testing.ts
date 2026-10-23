import { Comparison, PlayerStats } from '@core/stats/stats.models';

export function playerStats(overrides: Partial<PlayerStats> = {}): PlayerStats {
  return {
    played: 42,
    solved: 34,
    winRate: 81,
    currentStreak: 5,
    maxStreak: 9,
    averageQuestions: 11.3,
    distribution: [
      { label: '1–5', min: 1, max: 5, count: 5 },
      { label: '6–10', min: 6, max: 10, count: 14 },
      { label: '11–20', min: 11, max: 20, count: 11 },
      { label: '21+', min: 21, max: null, count: 4 },
    ],
    recentDays: Array.from({ length: 14 }, (_, i) => ({
      date: `2026-10-${String(i + 1).padStart(2, '0')}`,
      outcome: i % 5 === 3 ? 'None' : i % 4 === 2 ? 'Unsolved' : 'Solved',
    })),
    ...overrides,
  };
}

export function comparison(overrides: Partial<Comparison> = {}): Comparison {
  return {
    period: 'Today',
    fasterThan: 78,
    playerCount: 500,
    leaderboard: [
      { rank: 1, username: 'quickwit', score: 3, solvedDays: 1, isYou: false, isSupporter: false },
      { rank: 2, username: 'marta_k', score: 4, solvedDays: 1, isYou: false, isSupporter: true },
      { rank: 2, username: 'lucky7', score: 4, solvedDays: 1, isYou: false, isSupporter: false },
    ],
    you: {
      rank: 412,
      username: 'jane_doe',
      score: 9,
      solvedDays: 1,
      isYou: true,
      isSupporter: false,
    },
    ...overrides,
  };
}
