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
import { firstValueFrom } from 'rxjs';
import { toApiError } from '@core/http/api-error';
import { Modal } from '@shared/ui/modal/modal';
import { AdminApi } from '../../data/admin-api';
import { PersonChangeResult, PersonDetails } from '../../data/admin.models';
import { parseWikipediaUrl, suggestedName } from '../wikipedia-url';

const MAX_ALIASES = 20;

/**
 * Adds a person from a pasted Wikipedia link (the backend stores the article text, its summary and its photo),
 * or, given `personId`, edits the names a guess is accepted under, whether the person is active, or deletes them.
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
  /** A person was added or changed; the list should reload. */
  readonly saved = output<void>();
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
  /** Set after adding: what was stored. */
  protected readonly result = signal<PersonChangeResult | null>(null);
  /** Summarizing the stored article again. */
  protected readonly summarizing = signal(false);
  /** Characters of a summary created again from this dialog. */
  protected readonly summarized = signal<number | null>(null);
  /** Length of the person's summary, or `null` while there is none. */
  protected readonly summaryLength = computed(
    () =>
      this.summarized() ??
      this.result()?.import?.summaryLength ??
      this.result()?.person.summary?.length ??
      this.person()?.summary?.length ??
      null,
  );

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
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.loading.set(false);
    }
  }

  protected acceptedNames(person: PersonDetails): string {
    return [person.displayName, ...person.aliases].join(', ');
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

  protected async summarize(personId: string): Promise<void> {
    if (this.summarizing()) {
      return;
    }

    this.summarizing.set(true);
    this.error.set(null);
    try {
      const summary = await firstValueFrom(this.api.summarize(personId));
      this.summarized.set(summary.length);
      this.saved.emit();
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.summarizing.set(false);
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
        this.result.set(
          await firstValueFrom(
            this.api.addFromWikipedia({
              wikipediaUrl: this.url().trim(),
              displayName: this.displayName().trim() || null,
              aliases: this.aliases(),
            }),
          ),
        );
      }
    } catch (error) {
      this.error.set(toApiError(error).message);
    } finally {
      this.saving.set(false);
    }
  }
}
