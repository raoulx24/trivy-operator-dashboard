import { effect, inject, Injectable, signal } from '@angular/core';
import { AppVersion } from '@api/models';
import { AppVersionsService } from '@api/services/app-versions.service';
import { Observable } from 'rxjs';
import { PersistenceService } from '../persistence/persistence.service';

export type SeverityColorByNameOption = 'all' | 'grayNulls' | 'grayBelowOne' | 'hideNonPositive';

@Injectable({
  providedIn: 'root',
})
export class SettingsService {
  readonly severityCssStyleByIdOptions: ReadonlyArray<SeverityColorByNameOption> = [
    'all',
    'grayNulls',
    'grayBelowOne',
    'hideNonPositive',
  ];

  private readonly defaultOption: SeverityColorByNameOption = 'grayBelowOne';

  private readonly appVersionsService = inject(AppVersionsService);
  private readonly persistence = inject(PersistenceService);

  // the default until restore() runs in app init (after PersistenceService.init(); this service is created before it)
  readonly severityCssStyleByIdOption = signal<SeverityColorByNameOption>(this.defaultOption);
  // nothing is written before restore(), so the default never overwrites the saved value
  private isRestored = false;

  constructor() {
    effect(() => {
      const option = this.severityCssStyleByIdOption();
      if (!this.isRestored) return;
      this.persistence.setString('severityCssStyleByIdOption', option);
    });
  }

  restore() {
    this.severityCssStyleByIdOption.set(this.readSeverityCssStyleByIdOption());
    this.isRestored = true;
  }

  private readSeverityCssStyleByIdOption(): SeverityColorByNameOption {
    const saved = this.persistence.getString('severityCssStyleByIdOption');
    if (saved === null) {
      return this.defaultOption;
    }
    if (this.severityCssStyleByIdOptions.includes(saved as SeverityColorByNameOption)) {
      return saved as SeverityColorByNameOption;
    }
    return this.defaultOption;
  }

  getAppVersion(): Observable<AppVersion> {
    return this.appVersionsService.getCurrentVersion();
  }
}
