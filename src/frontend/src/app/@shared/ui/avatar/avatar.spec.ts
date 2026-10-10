import { TestBed } from '@angular/core/testing';
import { Avatar } from './avatar';

describe('Avatar', () => {
  function render(
    inputs: { imageUrl?: string | null; name?: string | null; thinking?: boolean } = {},
  ) {
    const fixture = TestBed.createComponent(Avatar);
    for (const [key, value] of Object.entries(inputs)) {
      fixture.componentRef.setInput(key, value);
    }
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows a question mark while the person is hidden', () => {
    const element = render();

    expect(element.querySelector('.mystery')?.textContent).toBe('?');
    expect(element.querySelector('img')).toBeNull();
    expect(element.classList).not.toContain('revealed');
  });

  it('shows the photo with the name as alt text once revealed', () => {
    const element = render({ imageUrl: '/api/game/today/image', name: 'Marie Curie' });

    const img = element.querySelector('img');
    expect(img?.getAttribute('src')).toBe('/api/game/today/image');
    expect(img?.getAttribute('alt')).toBe('Marie Curie');
    expect(element.querySelector('.mystery')).toBeNull();
    expect(element.classList).toContain('revealed');
  });

  it('pulses while thinking, but not once revealed', () => {
    expect(render({ thinking: true }).classList).toContain('thinking');
    expect(render({ thinking: true, imageUrl: '/api/game/today/image' }).classList).not.toContain(
      'thinking',
    );
  });
});
