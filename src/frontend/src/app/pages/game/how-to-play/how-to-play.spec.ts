import { TestBed } from '@angular/core/testing';
import { HowToPlay } from './how-to-play';

describe('HowToPlay', () => {
  async function render(signedIn: boolean) {
    const fixture = TestBed.createComponent(HowToPlay);
    fixture.componentRef.setInput('questionLimit', 100);
    fixture.componentRef.setInput('signedIn', signedIn);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('lists the steps with the possible answers and the daily limit', async () => {
    const element = await render(false);

    expect([...element.querySelectorAll('.lead')].map((lead) => lead.textContent?.trim())).toEqual([
      'Ask yes/no questions about the hidden person.',
      'Guess by asking for a name.',
      'One person a day, the same for everyone.',
    ]);
    expect(
      [...element.querySelectorAll('app-answer-badge')].map((badge) => badge.textContent?.trim()),
    ).toEqual(['Yes', 'No', "Don't know", 'Correct']);
    expect(element.textContent).toContain('Up to 100 questions.');
    expect(element.textContent).toContain('No account needed');
  });

  it('does not suggest signing up to signed-in players', async () => {
    const element = await render(true);

    expect(element.textContent).not.toContain('No account needed');
  });
});
