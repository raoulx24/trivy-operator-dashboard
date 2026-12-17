import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom, forkJoin, Observable, timeout } from 'rxjs';

import { AppVersion } from '@api/models';
import { BackendSettingsDto } from '@api/models/backend-settings-dto';
import { BackendSettingsService } from '@api/services/backend-settings.service';
import { RetryPolicy, retryWithBackoff } from '@shared/utils/retry-policy.utils';
import { injectLogger } from '../logging/inject-logger';
import { trivyMigrations } from '../migration/migration.constants';
import { MigrationService } from '../migration/migration.service';
import { PersistenceService } from '../persistence/persistence.service';
import { CurrentUserStateService } from './current-user.service';
import { DarkModeService } from './dark-mode.service';
import { SettingsService } from './settings.service';

@Injectable({
  providedIn: 'root',
})
export class MainAppInitService {
  defaultBackendSettingsDto: BackendSettingsDto | null = null;
  private readonly _backendSettingsDto = signal<BackendSettingsDto>({
    trivyReportConfigDtos: [],
    isDefaultContextUsed: true,
    isFileRepositoryUsed: false,
    isKubeConfigUsed: false,
    isNamespaceListUsed: false,
    vrHistoryMaxAgeDays: 14,
    // off until the backend says otherwise, so nothing of them flashes before the settings arrive
    isCveDetailsEnabled: false,
    isAdvisoryDetailsEnabled: false,
    isCveEnrichmentEnabled: false,
    // off until the backend says otherwise, so the history menu items do not flash before the settings arrive
    isVrHistoryEnabled: false,
    isEolEnabled: false,
    isImageUpdatesEnabled: false,
    // off until the backend says otherwise
    isScanOnDemandEnabled: false,
    scanOnDemandAllowedReportTypes: [],
  });
  readonly backendSettingsDto = this._backendSettingsDto.asReadonly();

  // retries forever (maxRetries defaults to Infinity): bootstrap waits on the boot screen in index.html until the
  // backend answers. The 10s cap means the app comes up within ~10s of the backend starting.
  private readonly initRetryPolicy = new RetryPolicy({ initialDelayMs: 500, maxDelayMs: 10_000 });

  private readonly log = injectLogger('App init');
  private readonly backendSettingsService = inject(BackendSettingsService);
  private readonly settingsService = inject(SettingsService);
  private readonly darkModeService = inject(DarkModeService);
  private readonly currentUserState = inject(CurrentUserStateService);
  private readonly migrationService = inject(MigrationService);
  private readonly persistence = inject(PersistenceService);

  async initializeApp(): Promise<void> {
    // first: everything below reads persisted data. Services created before this point (dark mode, settings) must not
    // read it in their constructors; they restore here instead.
    await this.persistence.init();
    this.darkModeService.restoreMode(); // no network needed; running it first avoids a light-mode flash
    this.settingsService.restore();

    const withResilience = <T>(source$: Observable<T>) =>
      source$.pipe(
        timeout(10_000),
        retryWithBackoff<T>(this.initRetryPolicy, {
          onRetry: (attempt, delayMs, err) => {
            // no toast: the toast host does not exist before bootstrap
            this.log.warn('Backend unavailable during app initialization, retrying.', {
              error: err,
              data: { attempt, delayMs: Math.round(delayMs) },
              toast: false,
            });
            this.setBootStatus(`Server unavailable, retrying (attempt ${attempt})…`);
          },
        }),
      );

    try {
      const { backendSettings, appVersion } = await firstValueFrom(
        forkJoin({
          backendSettings: withResilience(this.backendSettingsService.getBackendSettings()),
          appVersion: withResilience(this.settingsService.getAppVersion()),
          // loaded here so the user button does not flash in after the first render
          currentUser: withResilience(this.currentUserState.load()),
        }),
      );

      this.defaultBackendSettingsDto = backendSettings;
      this.mergeBackendSettingsDto(backendSettings);
      this.applyMigrations(appVersion);
    } catch (err) {
      // no toast: a failing initializer aborts bootstrap, so no toast host exists yet
      this.log.error('Error during app initialization.', { error: err, toast: false });
      // only non-transient errors get here (transient ones retry forever); without this the spinner would never stop
      document.querySelector('.boot-spinner')?.remove();
      this.setBootStatus('The app could not start. See the browser console for details, then reload the page.');
      throw err;
    }
  }

  updateBackendSettingsTrivyReportConfigDto(newIds: string[]) {
    const newTrivyReportConfig = (
      this.defaultBackendSettingsDto ?? { trivyReportConfigDtos: [] }
    ).trivyReportConfigDtos?.map((dto) => {
      if (dto.enabled) {
        return { ...dto, enabled: newIds.includes(dto.id ?? '') };
      }
      return dto;
    });

    // const clone = JSON.parse(JSON.stringify(original)) as typeof original;
    this._backendSettingsDto.update((item) => {
      const newItem: BackendSettingsDto = {
        isDefaultContextUsed: this.defaultBackendSettingsDto?.isDefaultContextUsed ?? false,
        isFileRepositoryUsed: this.defaultBackendSettingsDto?.isFileRepositoryUsed ?? false,
        isNamespaceListUsed: this.defaultBackendSettingsDto?.isNamespaceListUsed ?? false,
        isKubeConfigUsed: this.defaultBackendSettingsDto?.isKubeConfigUsed ?? false,
        trivyReportConfigDtos: newTrivyReportConfig,
        vrHistoryMaxAgeDays: this.defaultBackendSettingsDto?.vrHistoryMaxAgeDays ?? 14,
        isCveDetailsEnabled: this.defaultBackendSettingsDto?.isCveDetailsEnabled ?? false,
        isAdvisoryDetailsEnabled: this.defaultBackendSettingsDto?.isAdvisoryDetailsEnabled ?? false,
        isCveEnrichmentEnabled: this.defaultBackendSettingsDto?.isCveEnrichmentEnabled ?? false,
        isVrHistoryEnabled: this.defaultBackendSettingsDto?.isVrHistoryEnabled ?? false,
        isEolEnabled: this.defaultBackendSettingsDto?.isEolEnabled ?? false,
        isImageUpdatesEnabled: this.defaultBackendSettingsDto?.isImageUpdatesEnabled ?? false,
        isScanOnDemandEnabled: this.defaultBackendSettingsDto?.isScanOnDemandEnabled ?? false,
        scanOnDemandAllowedReportTypes: this.defaultBackendSettingsDto?.scanOnDemandAllowedReportTypes ?? [],
        scanOnDemandUnavailableReason: this.defaultBackendSettingsDto?.scanOnDemandUnavailableReason,
      };
      return newItem;
    });

    this.persistence.setString('backendSettings.trivyReportConfig', newIds.join(','));
    this.persistence.setString(
      'backendSettings.trivyReportConfig.defaultsPreviousSession',
      (this.defaultBackendSettingsDto?.trivyReportConfigDtos?.filter((x) => x.enabled).map((x) => x.id) ?? []).join(
        ',',
      ),
    );
  }

  private mergeBackendSettingsDto(backendSettingsDto: BackendSettingsDto) {
    const previousItems = this.parseIds(
      this.persistence.getString('backendSettings.trivyReportConfig.defaultsPreviousSession'),
    );
    const itemsToAdd = (
      backendSettingsDto.trivyReportConfigDtos?.filter((x) => x.enabled)?.map((x) => x.id ?? '') ?? []
    ).filter((x) => !previousItems.includes(x));
    // an empty saved value means "no reports enabled", not "no saved value"
    const savedRaw = this.persistence.getString('backendSettings.trivyReportConfig');
    const savedItems: string[] =
      savedRaw !== null
        ? this.parseIds(savedRaw)
        : (backendSettingsDto.trivyReportConfigDtos?.filter((x) => x.enabled).map((x) => x.id ?? '') ?? []);
    const mergedItems = [...savedItems, ...itemsToAdd.filter((item) => !savedItems.includes(item))];
    this.updateBackendSettingsTrivyReportConfigDto(mergedItems);
  }

  // the boot screen lives inside <app-root> in index.html and is replaced when bootstrap completes
  private setBootStatus(text: string) {
    const status = document.getElementById('boot-status');
    if (status) status.textContent = text;
  }

  private parseIds(raw: string | null): string[] {
    return raw ? raw.split(',').filter((id) => id !== '') : [];
  }

  private applyMigrations(appVersion: AppVersion) {
    const appVersionKeyName = 'settings.appVersion';
    const savedAppVersion = this.persistence.getString(appVersionKeyName) ?? '1.0';

    this.migrationService.applyTableMigrations(savedAppVersion, appVersion.fileVersion ?? '1.0', trivyMigrations);
    //this.migrationService.applyTableMigrations("1.6", "1.7", trivyMigrations);

    this.persistence.setString(appVersionKeyName, appVersion.fileVersion ?? '1.0');
  }
}

export function initializeAppFactory(service: MainAppInitService): Promise<void> {
  return service.initializeApp(); // Return the actual Promise
}
