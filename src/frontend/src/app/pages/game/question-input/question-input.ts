import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  input,
  output,
  viewChild,
} from '@angular/core';
import { MAX_QUESTION_LENGTH } from '../data/game.models';

/** Question field with the Ask button; Enter submits. */
@Component({
  selector: 'app-question-input',
  templateUrl: './question-input.html',
  styleUrl: './question-input.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuestionInput {
  readonly value = input('');
  readonly disabled = input(false);
  readonly pending = input(false);
  readonly error = input<string | null>(null);
  readonly placeholder = input('Ask a yes/no question…');

  readonly valueChange = output<string>();
  readonly submitted = output<void>();

  protected readonly maxLength = MAX_QUESTION_LENGTH;
  private readonly field = viewChild.required<ElementRef<HTMLInputElement>>('field');

  protected onInput(event: Event): void {
    this.valueChange.emit((event.target as HTMLInputElement).value);
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    if (!this.disabled() && !this.pending()) {
      this.submitted.emit();
    }
  }

  focus(): void {
    this.field().nativeElement.focus();
  }
}
