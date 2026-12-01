import { effect, inject, Injectable, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { AppVersion } from '@api/models';
import { AppVersionsService } from '@api/services/app-versions.service';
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

  readonly severityCssStyleByIdOption = signal<SeverityColorByNameOption>(this.restoreSeverityCssStyleByIdOption());

  constructor() {
    effect(() => {
      this.persistence.setString('severityCssStyleByIdOption', this.severityCssStyleByIdOption());
    });
  }

  private restoreSeverityCssStyleByIdOption(): SeverityColorByNameOption {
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
