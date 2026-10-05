import { TestBed } from '@angular/core/testing';
import { ThemeStore } from './theme.store';

describe('ThemeStore', () => {
  afterEach(() => {
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
  });

  it('follows the system until the player picks a theme', () => {
    const store = TestBed.inject(ThemeStore);

    expect(store.theme()).toBe('light');
    expect(document.documentElement.dataset['theme']).toBeUndefined();
  });

  it('toggles, applies and remembers the choice', () => {
    TestBed.inject(ThemeStore).toggle();

    expect(document.documentElement.dataset['theme']).toBe('dark');
    expect(localStorage.getItem('guess-who.theme')).toBe('dark');
  });

  it('restores a remembered choice', () => {
    localStorage.setItem('guess-who.theme', 'dark');

    expect(TestBed.inject(ThemeStore).theme()).toBe('dark');
    expect(document.documentElement.dataset['theme']).toBe('dark');
  });
});
