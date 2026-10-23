import { TestBed } from '@angular/core/testing';
import { SupporterBadge } from './supporter-badge';

describe('SupporterBadge', () => {
  it('is an image labelled for assistive technology', () => {
    const fixture = TestBed.createComponent(SupporterBadge);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;

    expect(host.getAttribute('role')).toBe('img');
    expect(host.getAttribute('aria-label')).toBe('Supporter');
    expect(host.querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
  });
});
