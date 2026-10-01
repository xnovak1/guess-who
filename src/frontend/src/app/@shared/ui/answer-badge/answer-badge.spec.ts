import { TestBed } from '@angular/core/testing';
import { AnswerBadge, BadgeAnswer } from './answer-badge';

describe('AnswerBadge', () => {
  function render(answer: BadgeAnswer | null) {
    const fixture = TestBed.createComponent(AnswerBadge);
    fixture.componentRef.setInput('answer', answer);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it.each([
    ['Yes', 'Yes', 'yes'],
    ['No', 'No', 'no'],
    ['DontKnow', "Don't know", 'idk'],
    ['Correct', 'Correct', 'correct'],
  ] as const)('shows %s as "%s"', (answer, label, variant) => {
    const element = render(answer);

    expect(element.textContent?.trim()).toBe(label);
    expect(element.classList).toContain(variant);
  });

  it('shows a waiting indicator without an answer', () => {
    const element = render(null);

    expect(element.querySelector('.dots')).not.toBeNull();
    expect(element.textContent?.trim()).toBe('Waiting for the answer');
  });
});
