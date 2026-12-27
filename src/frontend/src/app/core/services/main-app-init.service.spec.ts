import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { BackendSettingsDto } from '@api/models/backend-settings-dto';
import { BackendSettingsService } from '@api/services/backend-settings.service';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { RecordingLogSink } from '../../../testing/recording-log-sink';
import { LOG_SINKS } from '../logging/log-sink';
import { trivyMigrations } from '../migration/migration.constants';
import { MigrationService } from '../migration/migration.service';
import { PersistenceService } from '../persistence/persistence.service';
import { CurrentUserStateService } from './current-user.service';
import { DarkModeService } from './dark-mode.service';
import { MainAppInitService } from './main-app-init.service';
import { SettingsService } from './settings.service';

const SAVED = 'backendSettings.trivyReportConfig';
const DEFAULTS = 'backendSettings.trivyReportConfig.defaultsPreviousSession';

// the report types of the backend: 'vr' enabled, '-vr' not
const settingsOf = (...types: string[]): BackendSettingsDto => ({
  trivyReportConfigDtos: types.map((type) => {
    const id = type.replace('-', '');
    return { id, name: id.toUpperCase(), enabled: !type.startsWith('-') };
  }),
  isDefaultContextUsed: false,
  isFileRepositoryUsed: true,
  isKubeConfigUsed: true,
  isNamespaceListUsed: true,
  vrHistoryMaxAgeDays: 30,
  isCveDetailsEnabled: true,
  isAdvisoryDetailsEnabled: true,
  isCveEnrichmentEnabled: true,
  isVrHistoryEnabled: true,
  isEolEnabled: true,
  isImageUpdatesEnabled: true,
  isScanOnDemandEnabled: true,
  scanOnDemandAllowedReportTypes: ['vr'],
  scanOnDemandUnavailableReason: 'none',
});

describe('MainAppInitService', () => {
  const calls: string[] = [];
  const applyTableMigrations = vi.fn();
  let sink: RecordingLogSink;
  let service: MainAppInitService;
  let persistence: PersistenceService;
  let getSettings: () => Observable<BackendSettingsDto>;

  beforeEach(() => {
    vi.useFakeTimers();
    calls.length = 0;
    applyTableMigrations.mockClear();
    sink = new RecordingLogSink();
    getSettings = () => of(settingsOf('vr', 'sbom', '-rbac'));

    TestBed.configureTestingModule({
      providers: [
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        { provide: LOG_SINKS, useValue: sink, multi: true },
        {
          provide: BackendSettingsService,
          useValue: { getBackendSettings: () => new Observable((o) => getSettings().subscribe(o)) },
        },
        {
          provide: SettingsService,
          useValue: {
            restore: () => calls.push('settings'),
            getAppVersion: () => of({ fileVersion: '2.0.0', informationalVersion: '2.0.0' }),
          },
        },
        { provide: DarkModeService, useValue: { restoreMode: () => calls.push('dark mode') } },
        { provide: CurrentUserStateService, useValue: { load: () => of(undefined) } },
        { provide: MigrationService, useValue: { applyTableMigrations } },
      ],
    });
    persistence = TestBed.inject(PersistenceService);
    service = TestBed.inject(MainAppInitService);

    document.body.innerHTML = '<div class="boot-spinner"></div><div id="boot-status"></div>';
  });

  afterEach(() => {
    vi.useRealTimers();
    document.body.innerHTML = '';
  });

  const enabledIds = () =>
    service
      .backendSettingsDto()
      .trivyReportConfigDtos.filter((x) => x.enabled)
      .map((x) => x.id);
  const bootStatus = () => document.getElementById('boot-status')?.textContent;

  it('reads the saved settings only after the persistence is ready', async () => {
    vi.spyOn(persistence, 'init').mockImplementation(async () => {
      await Promise.resolve();
      calls.push('persistence');
    });
    await service.initializeApp();

    expect(calls).toEqual(['persistence', 'dark mode', 'settings']);
  });

  describe('the enabled report types', () => {
    it.each([
      ['are the ones of the backend at the first start', null, null, ['vr', 'sbom']],
      ['are the saved ones', 'vr', 'vr,sbom', ['vr']],
      ['are none when none is saved as enabled', '', 'vr,sbom', []],
      ['get the types the backend enabled since the last time', 'vr', 'vr', ['vr', 'sbom']],
      ['get the new types also when none was enabled', '', 'vr', ['sbom']],
      ['never have one the backend disabled', 'vr,rbac', 'vr,sbom,rbac', ['vr']],
      ['never have one the backend does not know', 'vr,old', 'vr,sbom,old', ['vr']],
    ])('%s', async (_, saved, defaults, expected) => {
      if (saved !== null) persistence.setString(SAVED, saved);
      if (defaults !== null) persistence.setString(DEFAULTS, defaults);

      await service.initializeApp();

      expect(enabledIds()).toEqual(expected);
    });

    it('stay as the user leaves them at the next start', async () => {
      await service.initializeApp();
      service.updateBackendSettingsTrivyReportConfigDto(['sbom']);
      expect(enabledIds()).toEqual(['sbom']);

      await service.initializeApp();
      expect(enabledIds()).toEqual(['sbom']);

      service.updateBackendSettingsTrivyReportConfigDto([]);
      await service.initializeApp();
      expect(enabledIds()).toEqual([]);
    });

    it('can be enabled again', async () => {
      await service.initializeApp();
      service.updateBackendSettingsTrivyReportConfigDto([]);
      service.updateBackendSettingsTrivyReportConfigDto(['vr']);

      expect(enabledIds()).toEqual(['vr']);
    });
  });

  // the dto is copied field by field: a new field of the backend is easily forgotten there
  it('keeps every other setting of the backend', async () => {
    const settings = settingsOf('vr');
    getSettings = () => of(settings);
    await service.initializeApp();

    expect(service.backendSettingsDto()).toEqual(settings);
  });

  describe('the migrations', () => {
    it.each([
      ['the saved version', '1.9.0', '1.9.0'],
      ['1.0 when none is saved', null, '1.0'],
    ])('start from %s, and the new version is saved', async (_, saved, from) => {
      if (saved) persistence.setString('settings.appVersion', saved);
      await service.initializeApp();

      expect(applyTableMigrations).toHaveBeenCalledExactlyOnceWith(from, '2.0.0', trivyMigrations);
      expect(persistence.getString('settings.appVersion')).toBe('2.0.0');
    });
  });

  describe('when the backend does not answer', () => {
    it('waits and asks again, and says so on the boot screen', async () => {
      const up = getSettings;
      getSettings = () => throwError(() => new HttpErrorResponse({ status: 503 }));
      const started = service.initializeApp();
      await vi.advanceTimersByTimeAsync(0);

      expect(bootStatus()).toBe('Server unavailable, retrying (attempt 1)…');
      expect(sink.entries[0]).toMatchObject({ level: 'warn', toast: false });
      expect(applyTableMigrations).not.toHaveBeenCalled();

      getSettings = up;
      await vi.advanceTimersByTimeAsync(500);
      await started;
      expect(enabledIds()).toEqual(['vr', 'sbom']);
    });

    it('asks again when an answer takes more than 10 s', async () => {
      const up = getSettings;
      getSettings = () => NEVER;
      const started = service.initializeApp();
      await vi.advanceTimersByTimeAsync(10_000);
      expect(bootStatus()).toContain('attempt 1');

      getSettings = up;
      await vi.advanceTimersByTimeAsync(500);
      await expect(started).resolves.toBeUndefined();
    });

    it('stops on an error that asking again does not solve, and says so', async () => {
      const refused = new HttpErrorResponse({ status: 403 });
      getSettings = () => throwError(() => refused);

      await expect(service.initializeApp()).rejects.toBe(refused);

      expect(document.querySelector('.boot-spinner')).toBeNull();
      expect(bootStatus()).toContain('The app could not start');
      expect(sink.entries[0]).toMatchObject({ level: 'error', toast: false });
      // nothing half done: the next start migrates from the same version
      expect(persistence.keysWithPrefix('')).toEqual([]);
    });
  });
});
