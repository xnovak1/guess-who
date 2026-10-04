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
  /** The compact fact sheet the answer engine reads exists; without it the person is not playable. */
  readonly hasSummary: boolean;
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
  /** The JSON summary of the article that the answer engine reads; may be of an older revision. */
  readonly summary: {
    readonly revisionId: number;
    readonly length: number;
    readonly createdAt: string;
  } | null;
}

/** Result of summarizing the stored article again (`POST …/knowledge/summarize`). */
export interface KnowledgeSummaryResult {
  readonly revisionId: number;
  readonly length: number;
}

/** Adds a person from their Wikipedia article (`POST /api/catalog/admin/persons/from-wikipedia`). */
export interface PersonFromWikipediaInput {
  readonly wikipediaUrl: string;
  /** Empty: the article title without its disambiguation suffix. */
  readonly displayName: string | null;
  /** Other names accepted as a correct guess. */
  readonly aliases: readonly string[];
}

export interface PersonInput {
  readonly displayName: string;
  readonly aliases: readonly string[];
  readonly wikipediaLanguage: string;
  readonly wikipediaTitle: string;
  readonly isActive: boolean;
}

export interface PersonChangeResult {
  readonly person: PersonDetails;
  /** `null` when the import of the article failed; `importError` says why. */
  readonly import: {
    readonly revisionId: number;
    readonly length: number;
    readonly imageImported: boolean;
    readonly exceedsRecommendedLength: boolean;
    /** Characters of the new summary; `null` when summarizing failed (`summaryError` says why). */
    readonly summaryLength: number | null;
    readonly summaryError: { readonly code: string; readonly description: string } | null;
  } | null;
  readonly importError: { readonly code: string; readonly description: string } | null;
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
