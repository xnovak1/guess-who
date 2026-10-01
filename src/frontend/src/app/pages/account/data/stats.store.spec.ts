import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { comparison, playerStats } from '../testing';
import { StatsStore } from './stats.store';

describe('StatsStore', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), StatsStore],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it("loads the player's stats and today's comparison", () => {
    const store = TestBed.inject(StatsStore);

    http.expectOne('/api/stats/me').flush(playerStats());
    http.expectOne('/api/stats/compare?period=today').flush(comparison());

    expect(store.mineStatus()).toBe('loaded');
    expect(store.mine()?.played).toBe(42);
    expect(store.comparison()?.fasterThan).toBe(78);
  });

  it('switches periods, keeping only the latest answer', () => {
    const store = TestBed.inject(StatsStore);
    http.expectOne('/api/stats/me').flush(playerStats());
    http.expectOne('/api/stats/compare?period=today').flush(comparison());

    store.selectPeriod('Week');
    store.selectPeriod('All');

    expect(store.period()).toBe('All');
    const week = http.expectOne('/api/stats/compare?period=week');
    expect(week.cancelled).toBe(true);
    http
      .expectOne('/api/stats/compare?period=all')
      .flush(comparison({ period: 'All', fasterThan: 64 }));
    expect(store.comparison()?.fasterThan).toBe(64);
  });

  it('reports a failure', () => {
    const store = TestBed.inject(StatsStore);

    http.expectOne('/api/stats/me').error(new ProgressEvent('error'));
    http.expectOne('/api/stats/compare?period=today').flush(comparison());

    expect(store.mineStatus()).toBe('error');
    expect(store.error()).toContain("Can't reach the server");
  });
});
