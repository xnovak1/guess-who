import { TestBed } from '@angular/core/testing';
import { GamePage } from './game-page';

describe('GamePage', () => {
  it('shows the hidden avatar', () => {
    const fixture = TestBed.createComponent(GamePage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('app-avatar .mystery')).not.toBeNull();
  });
});
