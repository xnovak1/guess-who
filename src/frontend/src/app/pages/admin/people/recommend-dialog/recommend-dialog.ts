import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { Modal } from '@shared/ui/modal/modal';
import { AdminApi } from '../../data/admin-api';
import { PersonRecommendation, RecommendationImportResult } from '../../data/admin.models';

/** How many people the admin can ask for at once. */
export const RECOMMENDATION_COUNTS = [10, 25, 50] as const;

type Step = 'pick' | 'review' | 'done';

/**
 * Recommends famous people from many fields who are not in the catalog yet. The admin unticks the ones they don't
 * want, and the rest are added at once; their imports then run in the background like any other person's.
 */
@Component({
  selector: 'app-recommend-dialog',
  imports: [Modal],
  templateUrl: './recommend-dialog.html',
  styleUrls: [
    '../../admin-common.css',
    '../person-dialog/person-dialog.css',
    './recommend-dialog.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecommendDialog {
  readonly closed = output<void>();
  /** People were added; the list should reload. The dialog stays open to show the outcome. */
  readonly imported = output<void>();

  protected readonly counts = RECOMMENDATION_COUNTS;
  protected readonly count = signal<number>(RECOMMENDATION_COUNTS[0]);
  protected readonly step = signal<Step>('pick');
  protected readonly loading = signal(false);
  protected readonly importing = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly recommendations = signal<readonly PersonRecommendation[]>([]);
  /** Wikipedia links of the people the admin keeps. */
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly results = signal<readonly RecommendationImportResult[]>([]);

  protected readonly selectedCount = computed(() => this.selected().size);
  protected readonly allSelected = computed(
    () =>
      this.recommendations().length > 0 && this.selectedCount() === this.recommendations().length,
  );
  protected readonly added = computed(() => this.results().filter((r) => r.person));
  protected readonly failed = computed(() =>
    this.results()
      .filter((r) => !r.person)
      .map((r) => ({ ...r, name: this.nameOf(r.wikipediaUrl) })),
  );
  protected readonly busy = computed(() => this.loading() || this.importing());

  private readonly api = inject(AdminApi);

  protected setCount(count: number): void {
    this.count.set(count);
  }

  protected async recommend(): Promise<void> {
    if (this.busy()) {
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    try {
      const people = await firstValueFrom(this.api.recommendPeople(this.count()));
      if (people.length === 0) {
        this.error.set('No new people were found. Try again in a moment.');
        return;
      }
      this.recommendations.set(people);
      this.selected.set(new Set(people.map((p) => p.wikipediaUrl)));
      this.step.set('review');
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.loading.set(false);
    }
  }

  protected toggle(person: PersonRecommendation, event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    this.selected.update((urls) => {
      const next = new Set(urls);
      if (checked) {
        next.add(person.wikipediaUrl);
      } else {
        next.delete(person.wikipediaUrl);
      }
      return next;
    });
  }

  protected toggleAll(): void {
    this.selected.set(
      this.allSelected() ? new Set() : new Set(this.recommendations().map((p) => p.wikipediaUrl)),
    );
  }

  protected isSelected(person: PersonRecommendation): boolean {
    return this.selected().has(person.wikipediaUrl);
  }

  protected back(): void {
    if (!this.busy()) {
      this.error.set(null);
      this.step.set('pick');
    }
  }

  protected async import(): Promise<void> {
    const people = this.recommendations().filter((p) => this.selected().has(p.wikipediaUrl));
    if (this.busy() || people.length === 0) {
      return;
    }

    this.importing.set(true);
    this.error.set(null);
    try {
      const results = await firstValueFrom(
        this.api.importRecommendations(
          people.map((p) => ({ wikipediaUrl: p.wikipediaUrl, displayName: p.name, aliases: [] })),
        ),
      );
      this.results.set(results);
      this.step.set('done');
      if (results.some((r) => r.person)) {
        this.imported.emit();
      }
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.importing.set(false);
    }
  }

  protected close(): void {
    if (!this.importing()) {
      this.closed.emit();
    }
  }

  private nameOf(wikipediaUrl: string): string {
    return (
      this.recommendations().find((p) => p.wikipediaUrl === wikipediaUrl)?.name ?? wikipediaUrl
    );
  }
}
