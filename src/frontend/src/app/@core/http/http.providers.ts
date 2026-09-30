import { EnvironmentProviders } from '@angular/core';
import { provideHttpClient, withFetch, withXsrfConfiguration } from '@angular/common/http';

/**
 * HTTP setup for the same-origin API (served under /api).
 * Auth is cookie based, so state-changing requests carry the antiforgery token
 * the backend issues in the XSRF-TOKEN cookie.
 */
export function provideApiHttp(): EnvironmentProviders {
  return provideHttpClient(
    withFetch(),
    withXsrfConfiguration({ cookieName: 'XSRF-TOKEN', headerName: 'X-XSRF-TOKEN' }),
  );
}
