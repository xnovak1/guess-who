import { TestBed } from '@angular/core/testing';
import { PlayerStats } from '@core/stats/stats.models';
import { playerStats } from '../testing';
import { MyStats } from './my-stats';

describe('MyStats', () => {
  function render(stats: PlayerStats | null) {
    const fixture = TestBed.createComponent(MyStats);
    fixture.componentRef.setInput('stats', stats);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows the four stat cards', () => {
    const element = render(playerStats());

    const cards = [...element.querySelectorAll('.card')].map((c) => [
      c.querySelector('.card-value')?.textContent?.trim(),
      c.querySelector('.card-label')?.textContent?.trim(),
    ]);
    expect(cards).toEqual([
      ['42', 'played'],
      ['81%', 'solved'],
      ['5', 'current streak'],
      ['11.3', 'avg questions'],
    ]);
  });

  it('scales the bars and highlights the most common bucket', () => {
    const element = render(playerStats());

    const bars = [...element.querySelectorAll<HTMLElement>('.bar')];
    expect(bars.map((b) => b.querySelector('.bar-label')?.textContent?.trim())).toEqual([
      '1–5',
      '6–10',
      '11–20',
      '21+',
    ]);
    expect(bars.map((b) => b.classList.contains('top'))).toEqual([false, true, false, false]);
    expect(bars[1].querySelector<HTMLElement>('.bar-fill')!.style.getPropertyValue('--fill')).toBe(
      '100%',
    );
    expect(bars[0].querySelector<HTMLElement>('.bar-fill')!.style.getPropertyValue('--fill')).toBe(
      '36%',
    );
  });

  it('marks the last 14 days with today last', () => {
    const element = render(playerStats());

    const days = [...element.querySelectorAll('.calendar .day')];
    expect(days).toHaveLength(14);
    expect(days[2].classList).toContain('unsolved');
    expect(days[3].classList).toContain('none');
    expect(days[13].classList).toContain('today');
    expect(days[0].getAttribute('aria-label')).toContain('Solved');
  });

  it('explains the empty chart before the first solve', () => {
    const element = render(playerStats({ solved: 0, averageQuestions: null }));

    expect(element.querySelector('.bars')).toBeNull();
    expect(element.textContent).toContain('Solve a day');
    expect(element.querySelectorAll('.card-value')[3].textContent?.trim()).toBe('–');
  });
});
