import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AskResponse, GameState } from './game.models';

@Injectable({ providedIn: 'root' })
export class GameApi {
  private readonly http = inject(HttpClient);

  getToday(): Observable<GameState> {
    return this.http.get<GameState>('/api/game/today');
  }

  ask(text: string): Observable<AskResponse> {
    return this.http.post<AskResponse>('/api/game/today/questions', { text });
  }
}
