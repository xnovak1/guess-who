import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PersonFilter, PersonRow } from './admin.models';
import { TYPING_DEBOUNCE_MS, pagedListStore } from './paged-list.store';

const People = pagedListStore<PersonRow, PersonFilter>({
  filter: { search: '', status: null, active: null, playable: null },
  sort: 'name',
  load: (api, query, filter) => api.getPersons(query, filter),
});

const URL = '/api/catalog/admin/dashboard/persons';

describe('pagedListStore', () => {
  let http: HttpTestingController;
  let list: InstanceType<typeof People>;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [People, provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    list = TestBed.inject(People);
  });

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  function expectRequest(params: string, total = 45, items: unknown[] = [{ id: '1' }]) {
    vi.advanceTimersByTime(0);
    const request = http.expectOne((r) => r.url === URL);
    expect(request.request.params.toString()).toBe(params);
    request.flush({ items, total, page: 1, pageSize: 20 });
  }

  it('loads the first page in the default order', () => {
    expectRequest('page=1&pageSize=20&sort=name&desc=false');

    expect(list.status()).toBe('loaded');
    expect(list.total()).toBe(45);
    expect(list.pageCount()).toBe(3);
  });

  it('cycles a column through ascending, descending and the default order', () => {
    expectRequest('page=1&pageSize=20&sort=name&desc=false');

    list.toggleSort('status');
    expectRequest('page=1&pageSize=20&sort=status&desc=false');
    list.toggleSort('status');
    expectRequest('page=1&pageSize=20&sort=status&desc=true');
    list.toggleSort('status');
    expectRequest('page=1&pageSize=20&sort=name&desc=false');
  });

  it('pages within bounds and resets to the first page on a new page size', () => {
    expectRequest('page=1&pageSize=20&sort=name&desc=false');

    list.setPage(3);
    expectRequest('page=3&pageSize=20&sort=name&desc=false');
    list.setPage(9);
    expectRequest('page=3&pageSize=20&sort=name&desc=false');
    list.setPageSize(50);
    expectRequest('page=1&pageSize=50&sort=name&desc=false');
  });

  it('sends filters, waiting for typing to pause', () => {
    expectRequest('page=1&pageSize=20&sort=name&desc=false');
    list.setPage(2);
    expectRequest('page=2&pageSize=20&sort=name&desc=false');

    list.setFilter({ search: 'cu' }, true);
    list.setFilter({ search: 'curie' }, true);
    vi.advanceTimersByTime(TYPING_DEBOUNCE_MS - 1);
    http.expectNone((r) => r.url === URL);
    vi.advanceTimersByTime(1);
    expectRequest('page=1&pageSize=20&sort=name&desc=false&search=curie');

    list.setFilter({ status: 'Planned', playable: false });
    expectRequest(
      'page=1&pageSize=20&sort=name&desc=false&search=curie&status=Planned&playable=false',
    );
  });

  it('reports failures and recovers on reload', () => {
    vi.advanceTimersByTime(0);
    http
      .expectOne((r) => r.url === URL)
      .flush({ detail: 'Server is down.' }, { status: 500, statusText: 'Error' });

    expect(list.status()).toBe('error');
    expect(list.error()).toBe('Server is down.');

    list.reload();
    expectRequest('page=1&pageSize=20&sort=name&desc=false');
    expect(list.status()).toBe('loaded');
  });
});
