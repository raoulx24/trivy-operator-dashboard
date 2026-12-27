import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { AppVersionsService } from '@api/services/app-versions.service';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { PersistenceService } from '../persistence/persistence.service';
import { DarkModeService } from './dark-mode.service';
import { SettingsService } from './settings.service';

let persistence: PersistenceService;

beforeEach(() => {
  TestBed.configureTestingModule({
    providers: [
      { provide: PersistenceService, useClass: InMemoryPersistenceService },
      { provide: AppVersionsService, useValue: {} },
    ],
  });
  persistence = TestBed.inject(PersistenceService);
});

describe('DarkModeService', () => {
  const KEY = 'mainSettings.isDarkMode';
  let isSystemDark: boolean;
  let onSystemChange: (event: { matches: boolean }) => void;

  beforeEach(() => {
    isSystemDark = false;
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: query.includes('dark') && isSystemDark,
      addEventListener: (_: string, listener: typeof onSystemChange) => (onSystemChange = listener),
    }));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    document.documentElement.className = '';
  });

  const create = () => TestBed.inject(DarkModeService);
  const isPageDark = () => {
    TestBed.tick();
    return document.documentElement.classList.contains(DarkModeService.DARK_MODE_SELECTOR);
  };
  const changeSystem = (isDark: boolean) => {
    isSystemDark = isDark;
    onSystemChange({ matches: isDark });
  };

  it.each([
    [true, false, 'dark', true],
    [false, true, 'light', false],
    [null, true, 'system', true],
    [null, false, 'system', false],
  ])('saved %s with a dark system %s is the mode %s', (saved, isDark, mode, expected) => {
    if (saved !== null) persistence.setBoolean(KEY, saved);
    isSystemDark = isDark;
    const service = create();
    // nothing before the saved mode is read
    expect(isPageDark()).toBe(false);
    service.restoreMode();

    expect([service.themeMode(), service.isDarkMode(), isPageDark()]).toEqual([mode, expected, expected]);
  });

  it('keeps the mode chosen, and forgets it for the one of the system', () => {
    const service = create();
    service.restoreMode();
    service.setThemeMode('dark');
    expect([persistence.getBoolean(KEY), isPageDark()]).toEqual([true, true]);

    service.setThemeMode('system');
    expect([persistence.getBoolean(KEY), service.themeMode(), isPageDark()]).toEqual([null, 'system', false]);
  });

  it('applies nothing before the saved mode is read, also when the system changes', () => {
    create();
    changeSystem(true);

    expect(isPageDark()).toBe(false);
  });

  it('follows the system only without a mode chosen', () => {
    const service = create();
    service.restoreMode();
    changeSystem(true);
    expect(isPageDark()).toBe(true);

    service.setThemeMode('light');
    changeSystem(false);
    changeSystem(true);
    expect(isPageDark()).toBe(false);
  });
});

describe('SettingsService', () => {
  const KEY = 'severityCssStyleByIdOption';

  it('reads the saved option, and keeps the default for one it does not know', () => {
    const service = TestBed.inject(SettingsService);
    expect(service.severityCssStyleByIdOption()).toBe('grayBelowOne');
    persistence.setString(KEY, 'all');
    service.restore();
    expect(service.severityCssStyleByIdOption()).toBe('all');

    persistence.setString(KEY, 'pink');
    service.restore();
    expect(service.severityCssStyleByIdOption()).toBe('grayBelowOne');
  });

  it('saves the option, but never the default over a value not read yet', () => {
    persistence.setString(KEY, 'all');
    const service = TestBed.inject(SettingsService);
    TestBed.tick();
    expect(persistence.getString(KEY)).toBe('all');

    service.restore();
    service.severityCssStyleByIdOption.set('hideNonPositive');
    TestBed.tick();
    expect(persistence.getString(KEY)).toBe('hideNonPositive');
  });
});
