import { TestBed } from '@angular/core/testing';
import { ProgressMeter } from './progress-meter';

describe('ProgressMeter', () => {
  function render(used: number, limit: number) {
    const fixture = TestBed.createComponent(ProgressMeter);
    fixture.componentRef.setInput('used', used);
    fixture.componentRef.setInput('limit', limit);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows the next question number, what is left and the share used', () => {
    const element = render(9, 30);

    expect(element.querySelector('.used')?.textContent?.trim()).toBe('Question 10 of 30');
    expect(element.querySelector('.left')?.textContent?.trim()).toBe('21 left');
    expect(element.querySelector('[role="progressbar"]')?.getAttribute('aria-valuenow')).toBe('9');
    expect(element.querySelector<HTMLElement>('.fill')?.style.width).toBe('30%');
    expect(element.classList).not.toContain('low');
  });

  it('turns to the accent when five or fewer questions are left', () => {
    expect(render(25, 30).classList).toContain('low');
  });
});
