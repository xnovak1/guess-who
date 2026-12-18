import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PersonDetails, PersonRecommendation } from '../../data/admin.models';
import { RecommendDialog } from './recommend-dialog';

const RECOMMENDATIONS = '/api/catalog/admin/persons/recommendations';

const people: PersonRecommendation[] = [
  {
    name: 'Ada Lovelace',
    wikipediaTitle: 'Ada_Lovelace',
    wikipediaUrl: 'https://en.wikipedia.org/wiki/Ada_Lovelace',
  },
  { name: 'Pelé', wikipediaTitle: 'Pelé', wikipediaUrl: 'https://en.wikipedia.org/wiki/Pel%C3%A9' },
  {
    name: 'Frida Kahlo',
    wikipediaTitle: 'Frida_Kahlo',
    wikipediaUrl: 'https://en.wikipedia.org/wiki/Frida_Kahlo',
  },
];

function details(person: PersonRecommendation): PersonDetails {
  return {
    id: person.wikipediaTitle,
    displayName: person.name,
    aliases: [],
    wikipediaLanguage: 'en',
    wikipediaTitle: person.wikipediaTitle,
    wikipediaUrl: person.wikipediaUrl,
    isActive: true,
    isPlayable: false,
    hasImage: false,
    knowledge: null,
    summary: null,
  };
}

describe('RecommendDialog', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  /** Lets the awaited request finish and the view update. */
  async function settle(fixture: { whenStable(): Promise<unknown> }): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }

  function button(root: HTMLElement, text: string): HTMLButtonElement {
    return [...root.querySelectorAll('button')].find((b) => b.textContent?.trim() === text)!;
  }

  it('recommends the chosen number of people, and imports only those left ticked', async () => {
    const fixture = TestBed.createComponent(RecommendDialog);
    const imported = vi.fn();
    fixture.componentInstance.imported.subscribe(imported);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    const radios = root.querySelectorAll<HTMLInputElement>('input[name="count"]');
    expect([...radios].map((r) => r.value)).toEqual(['10', '25', '50']);
    radios[1].click();
    await fixture.whenStable();
    button(root, 'Get recommendations').click();
    await fixture.whenStable();
    expect(button(root, 'Finding people…').disabled).toBe(true);

    const request = http.expectOne(RECOMMENDATIONS);
    expect(request.request.body).toEqual({ count: 25 });
    request.flush(people);
    await settle(fixture);

    const rows = root.querySelectorAll<HTMLLIElement>('.people li');
    expect([...rows].map((r) => r.querySelector('.person-name')!.textContent)).toEqual([
      'Ada Lovelace',
      'Pelé',
      'Frida Kahlo',
    ]);
    expect(rows[1].querySelector('a')!.getAttribute('href')).toBe(people[1].wikipediaUrl);
    expect(root.textContent).toContain('3 of 3 selected');

    // Decline Pelé.
    rows[1].querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await fixture.whenStable();
    expect(root.textContent).toContain('2 of 3 selected');

    button(root, 'Import 2 people').click();
    const importRequest = http.expectOne(`${RECOMMENDATIONS}/import`);
    expect(importRequest.request.body).toEqual({
      people: [
        { wikipediaUrl: people[0].wikipediaUrl, displayName: 'Ada Lovelace', aliases: [] },
        { wikipediaUrl: people[2].wikipediaUrl, displayName: 'Frida Kahlo', aliases: [] },
      ],
    });
    importRequest.flush([
      { wikipediaUrl: people[0].wikipediaUrl, person: details(people[0]), error: null },
      {
        wikipediaUrl: people[2].wikipediaUrl,
        person: null,
        error: { code: 'person.already_exists', description: 'Already in the catalog.' },
      },
    ]);
    await settle(fixture);

    expect(imported).toHaveBeenCalledOnce();
    expect(root.querySelector('h2')!.textContent).toContain('1 person added');
    expect(root.querySelector('.failed')!.textContent).toContain('Frida Kahlo');
    expect(root.querySelector('.failed')!.textContent).toContain('Already in the catalog.');
  });

  it('can untick and tick everyone at once, and import nobody', async () => {
    const fixture = TestBed.createComponent(RecommendDialog);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    button(root, 'Get recommendations').click();
    http.expectOne(RECOMMENDATIONS).flush(people);
    await settle(fixture);

    button(root, 'Select none').click();
    await fixture.whenStable();
    expect(root.textContent).toContain('0 of 3 selected');
    expect(button(root, 'Import 0 people').disabled).toBe(true);

    button(root, 'Select all').click();
    await fixture.whenStable();
    expect(button(root, 'Import 3 people').disabled).toBe(false);
  });

  it('shows why recommending failed and lets the admin try again', async () => {
    const fixture = TestBed.createComponent(RecommendDialog);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    button(root, 'Get recommendations').click();
    http
      .expectOne(RECOMMENDATIONS)
      .flush(
        { title: 'The recommendation model could not suggest people.', status: 503 },
        { status: 503, statusText: 'Service Unavailable' },
      );
    await settle(fixture);

    expect(root.querySelector('[role="alert"]')).not.toBeNull();
    expect(button(root, 'Get recommendations').disabled).toBe(false);
  });
});
