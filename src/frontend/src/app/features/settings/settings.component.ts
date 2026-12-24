import { ChangeDetectionStrategy, Component, computed, effect, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ButtonModule } from '@openng/optimus-ui/button';
import { CardModule } from '@openng/optimus-ui/card';
import { CheckboxModule } from '@openng/optimus-ui/checkbox';
import { InputTextModule } from '@openng/optimus-ui/inputtext';
import { PanelModule } from '@openng/optimus-ui/panel';
import { SelectButtonModule } from '@openng/optimus-ui/selectbutton';
import { TableModule } from '@openng/optimus-ui/table';
import { TagModule } from '@openng/optimus-ui/tag';

import { BackendSettingsDto } from '@api/models/backend-settings-dto';
import { PersistenceService } from '@core/persistence/persistence.service';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { SettingsService, SeverityColorByNameOption } from '@core/services/settings.service';
import { OptimusTableStateUtil } from '@shared/utils/optimus-table-state.util';
import { ClearTablesOptions, SavedCsvFileName, TrivyReportConfig } from './settings.types';

import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '@shared/pipes/severity-name-by-id.pipe';
import { VulnerabilityCountPipe } from '@shared/pipes/vulnerability-count.pipe';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';

// how the tags of the counts by severity look; the order is the one of the select button
const SEVERITY_OPTIONS: { id: SeverityColorByNameOption; label: string; description: string }[] = [
  { id: 'all', label: 'All', description: 'Every count is in full color.' },
  { id: 'grayNulls', label: 'Non Null', description: 'Missing counts are faint; zeros are in full color.' },
  { id: 'grayBelowOne', label: 'Non Zero', description: 'Zeros and missing counts are faint.' },
  { id: 'hideNonPositive', label: 'Only Non Zero', description: 'Zeros and missing counts are hidden.' },
];

// counts, zeros and a missing one (-1), so every option looks different
const SEVERITY_SAMPLE: { severityId: number; count: number }[] = [
  { severityId: 0, count: 2 },
  { severityId: 1, count: 14 },
  { severityId: 2, count: 0 },
  { severityId: 3, count: 37 },
  { severityId: 4, count: -1 },
];

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [
    FormsModule,
    ButtonModule,
    CardModule,
    CheckboxModule,
    InputTextModule,
    PanelModule,
    SelectButtonModule,
    TableModule,
    TagModule,
    VulnerabilityCountPipe,
    SeverityCssStyleByIdPipe,
    SeverityNameByIdPipe,
    TrivyBoxComponent,
  ],
  templateUrl: './settings.component.html',
  styleUrl: './settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsComponent implements OnInit {
  public clearTablesOptions = signal<ClearTablesOptions[]>([]);
  public csvFileNames = signal<SavedCsvFileName[]>([]);
  public trivyReportConfigs = signal<TrivyReportConfig[]>([]);

  private readonly mainAppInitService = inject(MainAppInitService);
  private readonly settingsService = inject(SettingsService);
  private readonly persistence = inject(PersistenceService);

  protected readonly severityOptions = SEVERITY_OPTIONS;
  protected readonly severitySample = SEVERITY_SAMPLE;
  protected readonly severityOption = computed(() =>
    SEVERITY_OPTIONS.find((x) => x.id === this.settingsService.severityCssStyleByIdOption())!,
  );

  constructor() {
    effect(() => {
      const updatedBackendSettingsDto = this.mainAppInitService.backendSettingsDto();
      this.loadTrivyReportsStates(updatedBackendSettingsDto);
    });
  }

  ngOnInit() {
    this.loadTableOptions();
    this.loadCsvFileNames();
  }

  onClearTableStatesSelected(_event: MouseEvent) {
    this.clearTablesOptions().forEach((option) => {
      const tableStateJson = this.persistence.getString(option.dataKey);
      if (tableStateJson) {
        if (option.all) {
          this.persistence.remove(option.dataKey);
        } else {
          const tableState = this.persistence.getObject(option.dataKey);
          if (!tableState) {
            return;
          }
          if (option.filters) {
            OptimusTableStateUtil.clearTableFilters(tableState);
          }
          if (option.sort) {
            OptimusTableStateUtil.clearTableMultiSort(tableState);
          }
          if (option.columnWidths) {
            OptimusTableStateUtil.clearTableColumnWidths(tableState);
          }
          if (option.columnOrder) {
            OptimusTableStateUtil.clearTableColumnOrder(tableState);
          }
          this.persistence.setObject(option.dataKey, tableState);
        }
      }
    });
    this.loadTableOptions();
  }

  onClearTableStatesAll(_event: MouseEvent) {
    this.clearTablesOptions().forEach((option) => {
      if (this.persistence.getString(option.dataKey)) {
        this.persistence.remove(option.dataKey);
      }
    });
    this.loadTableOptions();
  }

  onUpdateCsvFileNames(_event: MouseEvent) {
    this.csvFileNames().forEach((x) => {
      this.persistence.setString(x.dataKey, x.savedCsvName);
    });
  }

  onUpdateTrivyReportsStates(_event: MouseEvent) {
    this.mainAppInitService.updateBackendSettingsTrivyReportConfigDto(
      this.trivyReportConfigs()
        .filter((x) => x.frontendEnabled)
        .map((x) => x.id),
    );
  }

  protected onSeverityOptionChange(option: SeverityColorByNameOption | null): void {
    // a click on the selected option may give null: the option stays
    if (option) {
      this.settingsService.severityCssStyleByIdOption.set(option);
    }
  }

  private loadTableOptions() {
    this.clearTablesOptions.set(
      this.persistence
        .keysWithPrefix(PersistenceService.trivyTableKeyPrefix)
        .sort((x, y) => (x > y ? 1 : -1))
        .map((x) => {
          return new ClearTablesOptions(x, x.slice(PersistenceService.trivyTableKeyPrefix.length));
        }),
    );
  }

  private loadCsvFileNames() {
    this.csvFileNames.set(
      this.persistence
        .keysWithPrefix(PersistenceService.csvFileNameKeyPrefix)
        .sort((x, y) => (x > y ? 1 : -1))
        .map((x) => {
          return {
            dataKey: x,
            description: x.slice(PersistenceService.csvFileNameKeyPrefix.length),
            savedCsvName: this.persistence.getString(x) ?? '',
          };
        }),
    );
  }

  private loadTrivyReportsStates(backendSettingsDto: BackendSettingsDto) {
    const defaultBackedSettings = this.mainAppInitService.defaultBackendSettingsDto ?? { trivyReportConfigDtos: [] };
    this.trivyReportConfigs.set(
      backendSettingsDto.trivyReportConfigDtos?.map((x) => ({
        id: x.id ?? '',
        name: x.name ?? '',
        backendEnabled: defaultBackedSettings.trivyReportConfigDtos?.find((def) => def.id === x.id)?.enabled ?? false,
        frontendEnabled: x.enabled ?? false,
      })) ?? [],
    );
  }
}
