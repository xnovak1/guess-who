import { TestBed } from '@angular/core/testing';
import { STARTER_QUESTIONS, StarterQuestions } from './starter-questions';

describe('StarterQuestions', () => {
  it('emits the question that was picked', () => {
    const fixture = TestBed.createComponent(StarterQuestions);
    const picked: string[] = [];
    fixture.componentInstance.picked.subscribe((question) => picked.push(question));
    fixture.detectChanges();

    const chips = (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>(
      '.chip',
    );
    expect(chips.length).toBe(STARTER_QUESTIONS.length);
    chips[1].click();

    expect(picked).toEqual([STARTER_QUESTIONS[1]]);
  });
});
