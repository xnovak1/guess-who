import { TestBed } from '@angular/core/testing';
import { Comparison, ComparisonPeriod } from '@core/stats/stats.models';
import { comparison } from '../testing';
import { Compare } from './compare';

describe('Compare', () => {
  function render(value: Comparison, period: ComparisonPeriod = 'Today') {
    const fixture = TestBed.createComponent(Compare);
    fixture.componentRef.setInput('comparison', value);
    fixture.componentRef.setInput('period', period);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  function rows(element: HTMLElement) {
    return [...element.querySelectorAll('.row')].map((r) => [
      r.querySelector('.rank')?.textContent?.trim(),
      r.querySelector('.name')?.textContent?.trim(),
      r.querySelector('.score')?.textContent?.trim(),
      r.classList.contains('you'),
    ]);
  }

  it('shows the percentile for the period', () => {
    const { element } = render(comparison());

    expect(element.querySelector('.percentile-value')?.textContent?.trim()).toBe('78%');
    expect(element.querySelector('.percentile')?.textContent).toContain('of players today');
    expect(element.querySelector('[role="meter"]')?.getAttribute('aria-valuenow')).toBe('78');
  });

  it('lists the leaderboard and appends your row after a gap', () => {
    const { element } = render(comparison());

    expect(rows(element)).toEqual([
      ['1', '@quickwit', '3', false],
      ['2', '@marta_k', '4', false],
      ['2', '@lucky7', '4', false],
      ['412', 'You', '9', true],
    ]);
    expect(element.querySelector('.gap')).not.toBeNull();
  });

  it('marks supporters with a badge', () => {
    const { element } = render(comparison());

    const badged = [...element.querySelectorAll('.row')]
      .filter((r) => r.querySelector('app-supporter-badge'))
      .map((r) => r.querySelector('.name')?.textContent?.trim());
    expect(badged).toEqual(['@marta_k']);
  });

  it('highlights you inside the leaderboard without repeating your row', () => {
    const you = {
      rank: 1,
      username: 'jane_doe',
      score: 2.5,
      solvedDays: 2,
      isYou: true,
      isSupporter: false,
    };
    const { element } = render(comparison({ leaderboard: [you], you }), 'Week');

    expect(rows(element)).toEqual([['1', 'You', '2.5', true]]);
    expect(element.querySelector('.gap')).toBeNull();
    expect(element.querySelector('.percentile')?.textContent).toContain('this week');
  });

  it('invites you to solve before comparing', () => {
    const { element } = render(comparison({ fasterThan: null, you: null }));

    expect(element.querySelector('.percentile-value')).toBeNull();
    expect(element.querySelector('.percentile')?.textContent).toContain('Solve a day today');
  });

  it('asks for another period', () => {
    const { fixture, element } = render(comparison());
    const chosen: ComparisonPeriod[] = [];
    fixture.componentInstance.periodChange.subscribe((p) => chosen.push(p));

    const chips = element.querySelectorAll<HTMLButtonElement>('.chip');
    expect(chips[0].getAttribute('aria-checked')).toBe('true');
    chips[2].click();

    expect(chosen).toEqual(['All']);
  });
});
