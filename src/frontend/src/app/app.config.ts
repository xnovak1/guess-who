import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { AuthStore } from '@core/auth/auth.store';
import { provideApiHttp } from '@core/http/http.providers';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    provideApiHttp(),
    // Know who is signed in (and hold an antiforgery token) before the first page asks anything.
    provideAppInitializer(() => inject(AuthStore).loadSession()),
  ],
};
