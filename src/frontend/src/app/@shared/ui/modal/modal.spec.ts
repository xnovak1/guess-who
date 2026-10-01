import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Modal } from './modal';

@Component({
  imports: [Modal],
  template: `
    <app-modal [open]="open()" labelledBy="title" (closed)="closedCount = closedCount + 1">
      <h2 id="title">Hello</h2>
    </app-modal>
  `,
})
class Host {
  readonly open = signal(false);
  closedCount = 0;
}

describe('Modal', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const dialog = (fixture.nativeElement as HTMLElement).querySelector('dialog')!;
    return { fixture, host: fixture.componentInstance, dialog };
  }

  it('opens and closes with the open input', () => {
    const { fixture, host, dialog } = render();
    expect(dialog.open).toBe(false);

    host.open.set(true);
    fixture.detectChanges();
    expect(dialog.open).toBe(true);
    expect(dialog.getAttribute('aria-labelledby')).toBe('title');

    host.open.set(false);
    fixture.detectChanges();
    expect(dialog.open).toBe(false);
  });

  it('asks to close on Esc and on a backdrop click, but not on a click inside', () => {
    const { fixture, host, dialog } = render();
    host.open.set(true);
    fixture.detectChanges();

    dialog.dispatchEvent(new Event('cancel', { cancelable: true }));
    dialog.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    dialog.querySelector('h2')!.dispatchEvent(new MouseEvent('click', { bubbles: true }));

    expect(host.closedCount).toBe(2);
  });
});
