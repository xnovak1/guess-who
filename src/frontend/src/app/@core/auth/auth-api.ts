import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { Credentials, Session } from './auth.models';

@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly http = inject(HttpClient);

  /** The current session; also (re)issues the antiforgery token cookie. */
  getSession(): Observable<Session> {
    return this.http.get<Session>('/api/auth/me');
  }

  register(credentials: Credentials): Observable<Session> {
    return this.http.post<Session>('/api/auth/register', credentials);
  }

  login(credentials: Credentials): Observable<Session> {
    return this.http.post<Session>('/api/auth/login', credentials);
  }

  logout(): Observable<void> {
    return this.http.post<void>('/api/auth/logout', {});
  }

  changePassword(currentPassword: string, newPassword: string): Observable<void> {
    return this.http.post<void>('/api/auth/change-password', { currentPassword, newPassword });
  }
}
