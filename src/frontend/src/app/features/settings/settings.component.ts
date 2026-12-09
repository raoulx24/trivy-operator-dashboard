import { ChangeDetectionStrategy, Component, effect, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ButtonModule } from '@openng/optimus-ui/button';
import { CardModule } from '@openng/optimus-ui/card';
import { CheckboxModule } from '@openng/optimus-ui/checkbox';
import { InputTextModule } from '@openng/optimus-ui/inputtext';
import { PanelModule } from '@openng/optimus-ui/panel';
import { SelectButtonModule, SelectButtonOptionClickEvent } from '@openng/optimus-ui/selectbutton';
import { TableModule } from '@openng/optimus-ui/table';
import { TagModule } from '@openng/optimus-ui/tag';

import { BackendSettingsDto } from '@api/models/backend-settings-dto';
import { PersistenceService } from '@core/persistence/persistence.service';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { SettingsService, SeverityColorByNameOption } from '@core/services/settings.service';
import { OptimusTableStateUtil } from '@shared/utils/optimus-table-state.util';
import { ClearTablesOptions, SavedCsvFileName, TrivyReportConfig } from './settings.types';

import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { VulnerabilityCountPipe } from '@shared/pipes/vulnerability-count.pipe';
import { sample } from 'rxjs';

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
  ],
  templateUrl: './settings.component.html',
  styleUrl: './settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsComponent implements OnInit {
  public clearTablesOptions = signal<ClearTablesOptions[]>([]);
  public csvFileNames = signal<SavedCsvFileName[]>([]);
  public trivyReportConfigs = signal<TrivyReportConfig[]>([]);

  severityCssStyleByIdOptions = signal<{ id: SeverityColorByNameOption; label: string }[]>([]);
  severityCssStyleByIdOptionIndex: number = 0;
  severityCssStyleByIdOptionValue = signal<SeverityColorByNameOption>('grayBelowOne');
  severityCssStyleByIdOptionDescription: string = '';

  private readonly mainAppInitService = inject(MainAppInitService);
  private readonly settingsService = inject(SettingsService);
  private readonly persistence = inject(PersistenceService);

  constructor() {
    effect(() => {
      const updatedBackendSettingsDto = this.mainAppInitService.backendSettingsDto();
      this.loadTrivyReportsStates(updatedBackendSettingsDto);
    });
  }

  ngOnInit() {
    this.loadTableOptions();
    this.loadCsvFileNames();
    this.loadSeverityColorByName();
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

  private loadSeverityColorByName() {
    this.setSeverityColorByNameOptionIndex(
      this.settingsService.severityCssStyleByIdOptions.indexOf(this.settingsService.severityCssStyleByIdOption()),
    );

    this.severityCssStyleByIdOptions.set(
      this.settingsService.severityCssStyleByIdOptions.map((x) => {
        let label = '';
        switch (x) {
          case 'all':
            label = 'All';
            break;
          case 'grayBelowOne':
            label = 'Non Zero';
            break;
          case 'grayNulls':
            label = 'Non Null';
            break;
          case 'hideNonPositive':
            label = 'Only Non Zero';
            break;
        }
        return { id: x, label: label };
      }),
    );
    this.severityCssStyleByIdOptionValue.set(this.settingsService.severityCssStyleByIdOption());
  }

  onSeverityCssStyleByIdOptionsClick(event: SelectButtonOptionClickEvent) {
    if (event.index !== undefined) {
      this.setSeverityColorByNameOptionIndex(event.index);
    }
  }

  private setSeverityColorByNameOptionIndex(index: number) {
    this.severityCssStyleByIdOptionIndex = index;
    this.settingsService.severityCssStyleByIdOption.set(
      this.settingsService.severityCssStyleByIdOptions[index] ?? this.settingsService.severityCssStyleByIdOption(),
    );
    switch (index) {
      case 0:
        this.severityCssStyleByIdOptionDescription = 'All are visible';
        break;
      case 1:
        this.severityCssStyleByIdOptionDescription = 'All not null (0 and above) are visible; rest are faint';
        break;
      case 2:
        this.severityCssStyleByIdOptionDescription = 'All above 0 are visible; rest are faint';
        break;
      case 3:
        this.severityCssStyleByIdOptionDescription = 'All above 0 are visible; rest are not';
        break;
    }
  }

  protected readonly sample = sample;
}
