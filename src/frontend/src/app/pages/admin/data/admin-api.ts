import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AdminOverview,
  GameDayRow,
  GameFilter,
  PageQuery,
  PagedResult,
  PersonFilter,
  PersonRow,
  TodayOverview,
  TodayPlayerFilter,
  TodayPlayerRow,
} from './admin.models';

const DASHBOARD = '/api/catalog/admin/dashboard';

type QueryValue = string | number | boolean | null | undefined;

/** Builds query parameters, leaving out empty values so the backend applies its defaults. */
export function toParams(values: Record<string, QueryValue>): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') {
      params = params.set(key, String(value));
    }
  }
  return params;
}

function pageParams(query: PageQuery): Record<string, QueryValue> {
  return {
    page: query.page,
    pageSize: query.pageSize,
    sort: query.sort,
    desc: query.sort ? query.desc : null,
  };
}

/** The admin dashboard's read models and the puzzle schedule. */
@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly http = inject(HttpClient);

  getToday(): Observable<TodayOverview> {
    return this.http.get<TodayOverview>(`${DASHBOARD}/today`);
  }

  getPersons(query: PageQuery, filter: PersonFilter): Observable<PagedResult<PersonRow>> {
    return this.http.get<PagedResult<PersonRow>>(`${DASHBOARD}/persons`, {
      params: toParams({
        ...pageParams(query),
        search: filter.search.trim(),
        status: filter.status,
        active: filter.active,
        playable: filter.playable,
      }),
    });
  }

  getGames(query: PageQuery, filter: GameFilter): Observable<PagedResult<GameDayRow>> {
    return this.http.get<PagedResult<GameDayRow>>(`${DASHBOARD}/games`, {
      params: toParams({
        ...pageParams(query),
        includePast: filter.includePast || null,
        search: filter.search.trim(),
        from: filter.from,
        to: filter.to,
      }),
    });
  }

  getOverview(): Observable<AdminOverview> {
    return this.http.get<AdminOverview>('/api/stats/admin/overview');
  }

  getTodayPlayers(
    query: PageQuery,
    filter: TodayPlayerFilter,
  ): Observable<PagedResult<TodayPlayerRow>> {
    return this.http.get<PagedResult<TodayPlayerRow>>('/api/stats/admin/today/players', {
      params: toParams({
        ...pageParams(query),
        search: filter.search.trim(),
        solved: filter.solved,
      }),
    });
  }

  /** Assigns a person to a game day (today only while it has no person yet). */
  schedule(date: string, personId: string): Observable<void> {
    return this.http.put<void>(`/api/catalog/admin/puzzles/${date}`, { personId });
  }

  /** URL of a person's photo; served to admins only. */
  imageUrl(personId: string): string {
    return `/api/catalog/admin/persons/${personId}/image`;
  }
}
