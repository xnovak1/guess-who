import {
  HttpClient,
  HttpContextToken,
  HttpErrorResponse,
  HttpInterceptorFn,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';

const RETRIED = new HttpContextToken(() => false);

/**
 * The antiforgery token is bound to the signed-in user, so it goes stale when the session expires or
 * changes in another tab. On that specific rejection, fetch a fresh token once and retry the request.
 */
export const antiforgeryRetryInterceptor: HttpInterceptorFn = (request, next) => {
  const http = inject(HttpClient);
  return next(request).pipe(
    catchError((error: unknown) => {
      if (!isAntiforgeryRejection(error) || request.context.get(RETRIED)) {
        return throwError(() => error);
      }
      return http
        .get('/api/auth/me')
        .pipe(
          switchMap(() => next(request.clone({ context: request.context.set(RETRIED, true) }))),
        );
    }),
  );
};

function isAntiforgeryRejection(error: unknown): boolean {
  return (
    error instanceof HttpErrorResponse &&
    error.status === 400 &&
    typeof error.error === 'object' &&
    error.error !== null &&
    (error.error as { code?: unknown }).code === 'antiforgery.invalid'
  );
}
