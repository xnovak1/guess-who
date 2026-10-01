import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { Comparison, ComparisonPeriod, PlayerStats } from './stats.models';

/** Statistics of the signed-in player. */
@Injectable({ providedIn: 'root' })
export class StatsApi {
  private readonly http = inject(HttpClient);

  getMine(): Observable<PlayerStats> {
    return this.http.get<PlayerStats>('/api/stats/me');
  }

  compare(period: ComparisonPeriod): Observable<Comparison> {
    return this.http.get<Comparison>('/api/stats/compare', {
      params: new HttpParams().set('period', period.toLowerCase()),
    });
  }
}
