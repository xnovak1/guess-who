import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  effect,
  input,
  output,
  viewChild,
} from '@angular/core';

/**
 * Modal dialog built on the native `<dialog>` element, which provides the top layer, focus containment and
 * focus restore. Closes on Esc and on a click on the backdrop; the parent owns the `open` state and reacts
 * to `closed`. Set `--modal-width` on the host to change the panel width.
 */
@Component({
  selector: 'app-modal',
  templateUrl: './modal.html',
  styleUrl: './modal.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Modal {
  readonly open = input(false);
  /** Id of the element that names the dialog. */
  readonly labelledBy = input<string | null>(null);
  /** `sheet` slides up from the bottom on phones; both are centered dialogs on wider screens. */
  readonly variant = input<'dialog' | 'sheet'>('dialog');
  readonly closed = output<void>();

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  constructor() {
    effect(() => {
      const dialog = this.dialog().nativeElement;
      // Environments without full <dialog> support (e.g. jsdom) fall back to toggling the attribute.
      if (this.open() && !dialog.open) {
        if (typeof dialog.showModal === 'function') {
          dialog.showModal();
        } else {
          dialog.setAttribute('open', '');
        }
      } else if (!this.open() && dialog.open) {
        if (typeof dialog.close === 'function') {
          dialog.close();
        } else {
          dialog.removeAttribute('open');
        }
      }
    });
  }

  protected onCancel(event: Event): void {
    // Esc: let the parent decide by closing through `open`.
    event.preventDefault();
    this.closed.emit();
  }

  protected onClick(event: MouseEvent): void {
    // The dialog fills the viewport around the panel, so a click on it itself is a click on the backdrop.
    if (event.target === this.dialog().nativeElement) {
      this.closed.emit();
    }
  }
}
