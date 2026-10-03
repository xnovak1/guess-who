/** Mirrors the backend admin dashboard contracts (`/api/catalog/admin/dashboard`, `/api/stats/admin`). */

export interface PagedResult<T> {
  readonly items: readonly T[];
  /** Items over all pages. */
  readonly total: number;
  readonly page: number;
  readonly pageSize: number;
}

/** Which page to load and in which order; `sort: null` is the list's default order. */
export interface PageQuery {
  readonly page: number;
  readonly pageSize: number;
  readonly sort: string | null;
  readonly desc: boolean;
}

export type ScheduleStatus = 'NotAssigned' | 'Played' | 'Planned' | 'Today';

export interface PersonRow {
  readonly id: string;
  readonly displayName: string;
  readonly aliases: readonly string[];
  readonly isActive: boolean;
  readonly isPlayable: boolean;
  readonly hasImage: boolean;
  readonly knowledgeFetchedAt: string | null;
  readonly status: ScheduleStatus;
  /** ISO date (yyyy-MM-dd). */
  readonly lastPlayed: string | null;
  readonly nextPlanned: string | null;
  readonly timesPlayed: number;
}

export interface PersonFilter {
  readonly search: string;
  readonly status: ScheduleStatus | null;
  readonly active: boolean | null;
  readonly playable: boolean | null;
}

export type GameDayState = 'Past' | 'Today' | 'Upcoming';

export interface GameDayRow {
  readonly date: string;
  readonly state: GameDayState;
  readonly personId: string | null;
  readonly personName: string | null;
  readonly players: number;
  readonly solved: number;
  readonly solveRate: number | null;
  readonly averageQuestions: number | null;
}

export interface GameFilter {
  readonly includePast: boolean;
  readonly search: string;
  readonly from: string | null;
  readonly to: string | null;
}

export interface PersonDetails {
  readonly id: string;
  readonly displayName: string;
  readonly aliases: readonly string[];
  readonly wikipediaLanguage: string;
  readonly wikipediaTitle: string;
  readonly wikipediaUrl: string;
  readonly isActive: boolean;
  readonly isPlayable: boolean;
  readonly hasImage: boolean;
  readonly knowledge: {
    readonly revisionId: number;
    readonly length: number;
    readonly fetchedAt: string;
  } | null;
}

export interface DaySummary {
  readonly date: string;
  readonly players: number;
  readonly solved: number;
  readonly averageQuestions: number | null;
}

export interface TodayOverview {
  readonly date: string;
  /** `null` when no person is ready to be played. */
  readonly person: PersonDetails | null;
  readonly summary: DaySummary;
}

export interface AdminOverview {
  readonly today: string;
  readonly users: { readonly registered: number; readonly newThisWeek: number };
  readonly todayActivity: {
    readonly players: number;
    readonly registered: number;
    readonly anonymous: number;
    readonly solved: number;
    readonly averageQuestions: number | null;
  };
  readonly allTime: {
    readonly players: number;
    readonly games: number;
    readonly solved: number;
    readonly winRate: number;
  };
  readonly catalog: {
    readonly people: number;
    readonly playable: number;
    readonly scheduledAhead: number;
  };
  readonly recentDays: readonly {
    readonly date: string;
    readonly players: number;
    readonly solved: number;
  }[];
}

export interface TodayPlayerRow {
  readonly username: string;
  readonly solved: boolean;
  readonly questions: number;
}

export interface TodayPlayerFilter {
  readonly search: string;
  readonly solved: boolean | null;
}
