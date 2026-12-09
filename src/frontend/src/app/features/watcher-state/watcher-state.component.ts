import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';

import { WatcherStatusDto } from '@api/models/watcher-status-dto';
import { WatcherStatusService } from '@api/services/watcher-status.service';

import { ApiWatcherStatusRecreatePost$Params } from '@api/fn/watcher-status/api-watcher-status-recreate-post';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { watcherStateColumns } from './watcher-state.constants';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { DialogModule } from '@openng/optimus-ui/dialog';
import { DataPageBase } from '@shared/abstracts/pages/data-page-base';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';
import { ReportSearchUtils } from '@shared/utils/report-search.utils';

@Component({
  selector: 'app-watcher-state',
  standalone: true,
  imports: [
    DialogModule,
    PageToolbarComponent,
    PillButtonComponent,
    SearchBoxComponent,
    ToolbarDirective,
    TrivyTableComponent,
  ],
  templateUrl: './watcher-state.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './watcher-state.component.scss',
})
export class WatcherStateComponent extends DataPageBase<WatcherStatusDto> implements OnInit {
  trivyTableColumns: TrivyTableColumn[] = [...watcherStateColumns];

  // the search of the page (in the header of the table): the k8s object, the mitigation and the last exception
  readonly search = signal<string>('');
  // the watchers of the last load (dataDtos of the base is a plain field, so the search works on this signal)
  protected readonly watchers = signal<WatcherStatusDto[]>([]);
  // the watchers the search keeps; the rows are filtered, not copied
  protected readonly visibleDtos = computed(() => {
    const term = ReportSearchUtils.normalize(this.search());
    const watchers = this.watchers();
    return term
      ? watchers.filter((x) =>
          ReportSearchUtils.textsMatch([x.kubernetesObjectType, x.mitigationMessage, x.lastException], term),
        )
      : watchers;
  });

  isRecreateWatcherDialogVisible: boolean = false;
  isActionStarted: boolean = false;
  requestedRecreateWatcher?: WatcherStatusDto;
  recreateWatcherResponseMessage?: string;
  recreateWatcherResponseError?: string;

  private readonly service = inject(WatcherStatusService);

  protected override dataDtosLoader = () => this.service.getWatcherStateInfos();

  protected override onGetDataDtos(dtos: WatcherStatusDto[]): void {
    super.onGetDataDtos(dtos);
    this.watchers.set(dtos);
  }

  ngOnInit() {
    this.initialize();
  }

  // protected override getTableDataDtos() {
  //   this.service.getWatcherStateInfos().subscribe({
  //     next: (res) => this.onGetWatcherStateInfos(res),
  //     error: (err) => this.onError(err),
  //   });
  // }
  //
  // onGetWatcherStateInfos(dtos: WatcherStatusDto[]) {
  //   dtos.forEach((dto) => {
  //     // dto.kubernetesObjectType = this.unPascalCase(dto.kubernetesObjectType, ['Cr']);
  //     dto.eventsGauge = (dto.eventsGauge ?? -1) < 0 ? -1 : dto.eventsGauge;
  //   });
  //   this.watcherStateInfoDtos.set(dtos);
  // }

  onRowActionRequested(event: { row: WatcherStatusDto; col: string }) {
    const { row, col } = event;

    if (col === 'recreateAction' && row.kubernetesObjectType) {
      this.requestedRecreateWatcher = row;
      this.recreateWatcherResponseMessage = undefined;
      this.recreateWatcherResponseError = undefined;
      this.isActionStarted = false;
      this.isRecreateWatcherDialogVisible = true;
    } else {
      this.log.warn('Cannot recreate watcher: missing type or incorrect action.', { toast: false });
    }
  }

  onRecreateWatcherRequested() {
    if (!this.requestedRecreateWatcher) return;

    this.isActionStarted = true;
    const params: ApiWatcherStatusRecreatePost$Params = {
      body: {
        contextName: this.kubernetesContextService.selectedContextSync ?? '',
        kubernetesObjectType: this.requestedRecreateWatcher.kubernetesObjectType,
        namespaceName: this.requestedRecreateWatcher.namespaceName ?? '', // Fallback if null
      },
    };

    this.service.apiWatcherStatusRecreatePost(params).subscribe({
      next: (resp) => {
        this.recreateWatcherResponseMessage = resp.message ?? '';
      },
      error: (err) => {
        this.recreateWatcherResponseMessage = 'Error recreating watcher.';
        if (err.status === 422) {
          const payload = err.error;
          this.recreateWatcherResponseError = payload ?? 'Unprocessable Entity.';
        } else {
          this.log.error('Unexpected error recreating watcher.', { error: err, toast: false }); // the dialog shows the failure
        }
      },
    });
  }
}
