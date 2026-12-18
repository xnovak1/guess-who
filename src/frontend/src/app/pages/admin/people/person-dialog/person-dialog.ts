import { DecimalPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { Modal } from '@shared/ui/modal/modal';
import { AdminApi } from '../../data/admin-api';
import { ImportJob, PersonChangeResult, PersonDetails } from '../../data/admin.models';
import { ImportEvent, ImportEvents, isUnfinished } from '../../data/import-events';
import { importBadge, importLabel } from '../../ui/labels';
import { parseWikipediaUrl, suggestedName } from '../wikipedia-url';

const MAX_ALIASES = 20;

/**
 * Adds a person from a pasted Wikipedia link, or, given `personId`, edits the names a guess is accepted under,
 * whether the person is active, or deletes them. The backend answers at once and imports the article text, its
 * summary and its photo in the background; the dialog follows that job live and can retry it when it fails.
 * A person whose summary is missing can have it created again from here.
 */
@Component({
  selector: 'app-person-dialog',
  imports: [Modal, DecimalPipe],
  templateUrl: './person-dialog.html',
  styleUrls: ['../../admin-common.css', './person-dialog.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PersonDialog implements OnInit {
  /** The person to edit; `null` adds a new one. */
  readonly personId = input<string | null>(null);
  /** Whether the person was ever a daily puzzle; those are kept for the game history and cannot be deleted. */
  readonly scheduled = input(false);
  readonly closed = output<void>();
  /** A person was added or changed and the dialog is done; the list should reload. */
  readonly saved = output<void>();
  /** Something the list shows changed (a person was added, an import queued); the dialog stays open. */
  readonly changed = output<void>();
  /** The person was deleted; the list should reload. */
  readonly deleted = output<void>();

  protected readonly url = signal('');
  protected readonly displayName = signal('');
  protected readonly aliases = signal<readonly string[]>([]);
  protected readonly newAlias = signal('');
  protected readonly isActive = signal(true);
  /** Showing the delete confirmation instead of the form. */
  protected readonly confirmingDelete = signal(false);
  protected readonly person = signal<PersonDetails | null>(null);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  /** Set after adding: the new person, read again once their import has finished. */
  protected readonly result = signal<PersonChangeResult | null>(null);
  /** The import job this dialog follows: the one adding queued, or the person's latest. */
  protected readonly job = signal<ImportJob | null>(null);
  /** Queuing an import or summary right now. */
  protected readonly queuing = signal(false);
  /** The person as last read: the one added, or the one edited. */
  private readonly current = computed(() => this.result()?.person ?? this.person());
  /** Length of the person's summary, or `null` while there is none. */
  protected readonly summaryLength = computed(() => this.current()?.summary?.length ?? null);
  protected readonly jobRunning = computed(() => {
    const job = this.job();
    return !!job && isUnfinished(job.status);
  });
  protected readonly importLabel = importLabel;
  protected readonly importBadge = importBadge;

  protected readonly article = computed(() => parseWikipediaUrl(this.url()));
  protected readonly namePlaceholder = computed(() => {
    const article = this.article();
    return article ? suggestedName(article) : 'From the article title';
  });
  protected readonly isEdit = computed(() => this.personId() !== null);
  protected readonly maxAliases = MAX_ALIASES;
  protected readonly canSave = computed(
    () =>
      !this.saving() &&
      !this.loading() &&
      (this.isEdit() ? !!this.person() && !!this.displayName().trim() : !!this.article()),
  );

  private readonly api = inject(AdminApi);

  constructor() {
    inject(ImportEvents)
      .events$.pipe(takeUntilDestroyed())
      .subscribe((event) => void this.onImportEvent(event));
  }

  async ngOnInit(): Promise<void> {
    const id = this.personId();
    if (!id) {
      return;
    }

    this.loading.set(true);
    try {
      const person = await firstValueFrom(this.api.getPerson(id));
      this.person.set(person);
      this.displayName.set(person.displayName);
      this.aliases.set(person.aliases);
      this.isActive.set(person.isActive);
      this.job.set(person.import ?? null);
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.loading.set(false);
    }
  }

  protected acceptedNames(person: PersonDetails): string {
    return [person.displayName, ...person.aliases].join(', ');
  }

  /** What the job is doing, or why it failed. */
  protected importDetail(job: ImportJob): string {
    switch (job.status) {
      case 'Queued':
        return 'waiting for a free worker';
      case 'Running':
        return job.kind === 'Summarize'
          ? 'summarizing the stored article'
          : 'downloading the article and summarizing it';
      case 'Succeeded':
        return '';
      case 'Failed':
        return job.error?.description ?? '';
    }
  }

  protected articleTitle(person: PersonDetails): string {
    return person.wikipediaTitle.replace(/_/g, ' ');
  }

  protected imageUrl(personId: string): string {
    return this.api.imageUrl(personId);
  }

  protected onInput(target: 'url' | 'displayName' | 'newAlias', event: Event): void {
    this[target].set((event.target as HTMLInputElement).value);
  }

  protected addAlias(): void {
    const alias = this.newAlias().trim();
    if (!alias) {
      return;
    }
    const known = [this.displayName().trim() || this.namePlaceholder(), ...this.aliases()];
    if (!known.some((name) => name.toLowerCase() === alias.toLowerCase())) {
      this.aliases.update((aliases) => [...aliases, alias]);
    }
    this.newAlias.set('');
  }

  protected onAliasKey(event: KeyboardEvent): void {
    // Enter adds the name instead of submitting the whole form.
    if (event.key === 'Enter') {
      event.preventDefault();
      this.addAlias();
    }
  }

  protected removeAlias(alias: string): void {
    this.aliases.update((aliases) => aliases.filter((a) => a !== alias));
  }

  /**
   * Queues the import again: only the summary when the article is stored, otherwise the article too.
   * The dialog then follows the new job.
   */
  protected async retry(person: PersonDetails): Promise<void> {
    if (this.queuing()) {
      return;
    }

    this.queuing.set(true);
    this.error.set(null);
    try {
      const job = await firstValueFrom(
        person.knowledge && !person.summary
          ? this.api.summarize(person.id)
          : this.api.refresh(person.id),
      );
      this.job.set(job);
      this.changed.emit();
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.queuing.set(false);
    }
  }

  private async onImportEvent(event: ImportEvent): Promise<void> {
    const followed = this.job();
    if (!followed) {
      return;
    }

    let job: ImportJob | null = null;
    if (event.type === 'import' && event.job.id === followed.id) {
      job = event.job;
    } else if (event.type === 'connected' && isUnfinished(followed.status)) {
      // Back after a dropped connection: the job may have moved on meanwhile.
      try {
        job = await firstValueFrom(this.api.getImportJob(followed.id));
      } catch {
        return;
      }
    }

    if (!job) {
      return;
    }

    this.job.set(job);
    if (!isUnfinished(job.status)) {
      await this.reloadPerson(job.personId);
    }
  }

  /** Reads the person again, so the photo, article and summary show what the import stored. */
  private async reloadPerson(personId: string): Promise<void> {
    try {
      const person = await firstValueFrom(this.api.getPerson(personId));
      const result = this.result();
      if (result) {
        this.result.set({ ...result, person });
      } else {
        this.person.set(person);
      }
    } catch {
      // The table still shows the outcome.
    }
  }

  protected onActive(event: Event): void {
    this.isActive.set((event.target as HTMLInputElement).checked);
  }

  protected askDelete(): void {
    this.error.set(null);
    this.confirmingDelete.set(true);
  }

  protected cancelDelete(): void {
    if (!this.saving()) {
      this.error.set(null);
      this.confirmingDelete.set(false);
    }
  }

  protected async delete(): Promise<void> {
    const person = this.person();
    if (!person || this.saving()) {
      return;
    }

    this.saving.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.deletePerson(person.id));
      this.deleted.emit();
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.saving.set(false);
    }
  }

  protected close(): void {
    if (this.saving()) {
      return;
    }
    if (this.result()) {
      this.saved.emit();
    }
    this.closed.emit();
  }

  protected async save(): Promise<void> {
    if (!this.canSave()) {
      return;
    }

    // A name still in the input counts too, so it is not lost by clicking Save instead of Add.
    this.addAlias();
    this.saving.set(true);
    this.error.set(null);
    try {
      const person = this.person();
      if (person) {
        await firstValueFrom(
          this.api.updatePerson(person.id, {
            displayName: this.displayName().trim(),
            aliases: this.aliases(),
            wikipediaLanguage: person.wikipediaLanguage,
            wikipediaTitle: person.wikipediaTitle,
            isActive: this.isActive(),
          }),
        );
        this.saved.emit();
      } else {
        const result = await firstValueFrom(
          this.api.addFromWikipedia({
            wikipediaUrl: this.url().trim(),
            displayName: this.displayName().trim() || null,
            aliases: this.aliases(),
          }),
        );
        this.result.set(result);
        this.job.set(result.import);
        // The table shows the new person and their import progress right away.
        this.changed.emit();
      }
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.saving.set(false);
    }
  }
}
