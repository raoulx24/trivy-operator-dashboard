import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  HostListener,
  inject,
  linkedSignal,
  signal,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ConfirmationService } from '@openng/optimus-ui/api';
import { ButtonModule } from '@openng/optimus-ui/button';
import { ConfirmDialogModule } from '@openng/optimus-ui/confirmdialog';
import { InputTextModule } from '@openng/optimus-ui/inputtext';
import { SelectButtonModule } from '@openng/optimus-ui/selectbutton';

import { OnDemandScanDto } from '@api/models/on-demand-scan-dto';
import { OnDemandScanResultDto } from '@api/models/on-demand-scan-result-dto';
import { ScanOnDemandService } from '@api/services/scan-on-demand.service';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { injectLogger } from '@core/logging/inject-logger';
import { PersistenceService } from '@core/persistence/persistence.service';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { ScanOnDemandHubService } from '@core/services/scan-on-demand-hub.service';
import { SCAN_ON_DEMAND_WRITE_POLICY } from '@core/services/scan-on-demand-write-policy';
import {
  PageToolbarFilterDirective,
  PageToolbarSubjectDirective,
} from '@shared/ui/page-toolbar/page-toolbar-slots.directive';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { PageToolbarAction } from '@shared/ui/page-toolbar/page-toolbar.types';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { isEscapeTaken } from '@shared/utils/escape.utils';

import { ScanOnDemandResultComponent } from './scan-on-demand-result/scan-on-demand-result.component';
import {
  CANCEL_FIELD,
  DELETE_FIELD,
  INSPECT_FIELD,
  isFinalScanState,
  onDemandScanColumns,
  OnDemandScanRow,
  previousDigests,
  reportTypeLabel,
  RESCAN_FIELD,
  SCAN_POLL_INTERVAL_MS,
  ScanSubmitRequest,
  SUBMIT_FORM_STORAGE_KEY,
  toScanRow,
} from './scan-on-demand.constants';

// one page, two views: the scans list with the submit form and, once a result is inspected, that result (a switcher in
// its header goes to another completed scan, a button back to the list)
// the list is read again whenever the hub says it changed (also while a result is inspected: the rail follows); while
// the hub is not connected, it is polled instead, as long as any scan is pending or running
@Component({
  selector: 'app-scan-on-demand',
  standalone: true,
  imports: [
    ButtonModule,
    ConfirmDialogModule,
    FormsModule,
    InputTextModule,
    PageToolbarComponent,
    PageToolbarFilterDirective,
    PageToolbarSubjectDirective,
    SelectButtonModule,
    ScanOnDemandResultComponent,
    SearchBoxComponent,
    ToolbarDirective,
    TrivyTableComponent,
  ],
  providers: [ConfirmationService],
  templateUrl: './scan-on-demand.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ScanOnDemandComponent {
  private readonly api = inject(ScanOnDemandService);
  private readonly hub = inject(ScanOnDemandHubService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly log = injectLogger('Scan on demand');
  private readonly destroyRef = inject(DestroyRef);
  private readonly persistence = inject(PersistenceService);

  private readonly settings = inject(MainAppInitService).backendSettingsDto;
  // the demo build may not scan: the actions are greyed out and the image field shows a fixed image
  readonly writePolicy = inject(SCAN_ON_DEMAND_WRITE_POLICY);
  readonly isEnabled = computed(() => this.settings().isScanOnDemandEnabled);
  readonly unavailableReason = computed(() => this.settings().scanOnDemandUnavailableReason ?? undefined);
  readonly allowedTypes = computed(() => this.settings().scanOnDemandAllowedReportTypes ?? []);

  readonly scans = signal<OnDemandScanDto[]>([]);
  readonly rows = computed<OnDemandScanRow[]>(() => {
    const scans = this.scans();
    const previous = previousDigests(scans);
    return scans.map((x) => toScanRow(x, previous.get(x.id), this.writePolicy.isAllowed));
  });
  // the search of the page (in the header of the table): the image, the digest, the state and the message
  readonly search = signal<string>('');
  // the rows the search keeps; the rows are filtered, not copied
  readonly visibleRows = computed<OnDemandScanRow[]>(() => {
    const search = this.search().toLowerCase();
    const rows = this.rows();

    return search
      ? rows.filter(
          (x) =>
            x.image.toLowerCase().includes(search) ||
            (x.imageDigest ?? '').toLowerCase().includes(search) ||
            x.state.toLowerCase().includes(search) ||
            (x.failureMessage ?? '').toLowerCase().includes(search),
        )
      : rows;
  });
  readonly isScansLoading = signal<boolean>(false);
  readonly columns: TrivyTableColumn[] = [...onDemandScanColumns];

  readonly isSubmitting = signal<boolean>(false);
  readonly submitError = signal<string | undefined>(undefined);

  // #region the submit form, in the toolbar: the image (the subject), the report types (a filter), Scan (an action); kept
  // in the local storage. The server validates everything again (registries, allowed types)
  readonly image = signal<string>(
    this.writePolicy.isAllowed
      ? ((this.persistence.getObject(SUBMIT_FORM_STORAGE_KEY)?.image as string | undefined) ?? '')
      : (this.writePolicy.image ?? ''),
  );
  // the remembered types that are still allowed; all of them when none (the ceiling from the backend settings)
  readonly selectedTypes = linkedSignal<string[]>(() => {
    const saved = this.persistence.getObject(SUBMIT_FORM_STORAGE_KEY)?.types;
    const remembered = Array.isArray(saved) ? this.allowedTypes().filter((x) => saved.includes(x)) : [];
    return remembered.length > 0 ? remembered : [...this.allowedTypes()];
  });
  readonly typeOptions = computed(() => this.allowedTypes().map((x) => ({ label: reportTypeLabel(x), value: x })));
  private readonly localError = signal<string | undefined>(undefined);
  // the note under the image: what is missing, else the server's answer to the last submit
  readonly formError = computed(() => this.localError() ?? this.submitError());
  // the types when not all of them, for the badge of the collapsed Filters button
  readonly changedTypes = computed(() => {
    const selected = this.selectedTypes();
    return selected.length === this.allowedTypes().length ? null : selected.map(reportTypeLabel).join(', ');
  });
  readonly toolbarActions = computed<PageToolbarAction[]>(() => [
    {
      id: 'scan',
      label: this.isSubmitting() ? 'Scanning…' : 'Scan',
      icon: 'pi pi-play',
      title: this.writePolicy.isAllowed
        ? 'Scan the image for the report types selected'
        : (this.writePolicy.reason ?? 'Scanning is not available'),
      disabled: this.isSubmitting() || !this.writePolicy.isAllowed,
    },
  ]);

  onImageChange(image: string) {
    this.image.set(image);
    this.onFormInputChange();
  }

  onTypesChange(types: string[]) {
    this.selectedTypes.set(types);
    this.onFormInputChange();
  }

  onToolbarAction(action: string) {
    if (action === 'scan') {
      this.submitForm();
    }
  }

  submitForm() {
    // Enter in the (read-only) image field, when this build may not scan
    if (!this.writePolicy.isAllowed) {
      return;
    }

    const image = this.image().trim();

    if (!image) {
      this.localError.set('Enter an image, e.g. nginx:1.29');
      return;
    }

    if (this.selectedTypes().length === 0) {
      this.localError.set('Select at least one report type');
      return;
    }

    this.localError.set(undefined);
    this.submit({ image, types: [...this.selectedTypes()] }, true);
  }

  private onFormInputChange() {
    this.localError.set(undefined);
    this.persistence.setObject(SUBMIT_FORM_STORAGE_KEY, { image: this.image(), types: this.selectedTypes() });
  }
  // #endregion

  readonly inspectedDigest = signal<string | undefined>(undefined);
  readonly result = signal<OnDemandScanResultDto | undefined>(undefined);
  // the tab of the result view: kept here, as the result view is made again for every image (it shows the same tab
  // when the new result has that report)
  readonly resultTab = signal<string>('VulnerabilityReport');
  readonly isCollapsed = computed(() => !!this.inspectedDigest());
  // the scan the inspected result came from (its requested types)
  readonly resultScan = computed(() => {
    const scanId = this.result()?.lastScanId;
    return scanId ? this.scans().find((x) => x.id === scanId) : undefined;
  });

  private pollTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    this.destroyRef.onDestroy(() => clearTimeout(this.pollTimer));

    // the first load, every change pushed by the hub, and every switch between pushed and polled
    effect(() => {
      this.hub.changes();
      this.hub.isConnected();
      if (this.isEnabled()) {
        untracked(() => this.loadScans());
      }
    });

    effect(() => {
      const digest = this.inspectedDigest();
      this.result.set(undefined);
      if (digest) {
        this.loadResult(digest);
      }
    });
  }

  // Esc leaves the result, unless it was for a dialog over it (the compare, the confirmation) or a popup
  @HostListener('document:keydown.escape', ['$event'])
  onEscape(event: Event) {
    if (this.isCollapsed() && !isEscapeTaken(event)) {
      this.expand();
    }
  }

  // #region list
  loadScans() {
    clearTimeout(this.pollTimer);
    this.isScansLoading.set(this.scans().length === 0);

    this.api.getOnDemandScans().subscribe({
      next: (scans) => {
        this.scans.set(scans);
        this.isScansLoading.set(false);
        // the fallback: no hub, so poll while anything can still change
        if (!this.hub.isConnected() && scans.some((x) => !isFinalScanState(x.state))) {
          this.pollTimer = setTimeout(() => this.loadScans(), SCAN_POLL_INTERVAL_MS);
        }
      },
      error: (error) => {
        this.isScansLoading.set(false);
        // no toast while the hub is down: the server is unreachable, which the alerts hub already reports
        this.log.error('The scans could not be loaded.', { error, toast: this.hub.isConnected() });
      },
    });
  }

  onRowAction(event: { row: OnDemandScanRow; col: string }) {
    if (event.col === RESCAN_FIELD) {
      this.confirmRescan(event.row.image, event.row.requestedReportTypes);
    } else if (event.col === CANCEL_FIELD) {
      this.cancelScan(event.row);
    } else if (event.col === DELETE_FIELD) {
      this.deleteScan(event.row);
    } else if (event.col === INSPECT_FIELD) {
      if (event.row.state === 'Completed' && event.row.imageDigest) {
        this.inspect(event.row.imageDigest);
      } else {
        this.log.info(`Only a completed scan has a result (this one is ${event.row.state}).`, { toast: true });
      }
    }
  }

  // a pending or running scan; the backend cancels it right after (its pod deleted, nothing stored) and the hub pushes
  // the change; 409 when it finished meanwhile
  cancelScan(scan: OnDemandScanDto) {
    if (isFinalScanState(scan.state)) {
      this.log.info(`Only a pending or running scan can be cancelled (this one is ${scan.state}).`, { toast: true });
      return;
    }

    this.confirmation.confirm({
      header: 'Cancel the scan',
      message: `Cancel the scan of ${scan.image}? Its pod is deleted and nothing is stored.`,
      icon: 'pi pi-times',
      acceptButtonProps: { label: 'Cancel scan', severity: 'danger' },
      rejectButtonProps: { label: 'Keep it', text: true },
      accept: () =>
        this.api.cancelOnDemandScan({ id: scan.id }).subscribe({
          next: () => this.loadScans(),
          error: (error: unknown) => {
            const detail = this.problemDetail(error);
            this.log.error(detail ?? 'The scan could not be cancelled.', { error });
            this.loadScans();
          },
        }),
    });
  }

  // the scan record and its result, if any; the backend refuses a pending or running scan (409)
  deleteScan(scan: OnDemandScanDto) {
    if (!isFinalScanState(scan.state)) {
      this.log.info(`Only a finished scan can be deleted (this one is ${scan.state}).`, { toast: true });
      return;
    }

    this.confirmation.confirm({
      header: 'Delete the scan',
      message: `Delete the scan of ${scan.image} and its result, if any? This can't be undone.`,
      icon: 'pi pi-trash',
      acceptButtonProps: { label: 'Delete', severity: 'danger' },
      rejectButtonProps: { label: 'Cancel', text: true },
      accept: () =>
        this.api.deleteOnDemandScan({ id: scan.id }).subscribe({
          next: () => this.loadScans(),
          error: (error: unknown) => {
            const detail = this.problemDetail(error);
            this.log.error(detail ?? 'The scan could not be deleted.', { error });
            this.loadScans();
          },
        }),
    });
  }
  // #endregion

  // #region submit
  // isFromForm: the image typed in the form is cleared once the scan is accepted (not for a re-scan)
  submit(request: ScanSubmitRequest, isFromForm = false) {
    this.isSubmitting.set(true);
    this.submitError.set(undefined);

    this.api.submitOnDemandScan({ body: { image: request.image, reportTypes: request.types } }).subscribe({
      next: (response) => {
        this.isSubmitting.set(false);
        // the image is gone, the types stay
        if (isFromForm) {
          this.onImageChange('');
        }
        if (response.isExisting) {
          this.log.info('The same scan is already waiting or running.', { toast: true });
        }
        this.loadScans();
      },
      error: (error: unknown) => {
        this.isSubmitting.set(false);
        this.submitError.set(this.problemDetail(error) ?? 'The scan could not be submitted.');
      },
    });
  }

  // asks first: a scan takes a pod, time and a registry pull
  private confirmRescan(image: string, types: string[]) {
    this.confirmation.confirm({
      header: 'Re-scan the image',
      message: `Scan ${image} again?`,
      icon: 'pi pi-refresh',
      acceptButtonProps: { label: 'Re-scan' },
      rejectButtonProps: { label: 'Cancel', text: true },
      accept: () => this.submit({ image, types }),
    });
  }
  // #endregion

  // #region result
  inspect(digest: string) {
    this.inspectedDigest.set(digest);
  }

  expand() {
    this.inspectedDigest.set(undefined);
  }

  onRescanResult() {
    const scan = this.resultScan();
    const image = this.result()?.image;
    if (scan) {
      this.confirmRescan(scan.image, scan.requestedReportTypes);
    } else if (image) {
      this.confirmRescan(image, this.allowedTypes());
    }
  }

  onDeleteResult() {
    const digest = this.inspectedDigest();
    if (!digest) {
      return;
    }

    this.confirmation.confirm({
      header: 'Delete the result',
      message: `Delete the result of ${this.result()?.image ?? digest} and its scans? This can't be undone.`,
      icon: 'pi pi-trash',
      acceptButtonProps: { label: 'Delete', severity: 'danger' },
      rejectButtonProps: { label: 'Cancel', text: true },
      accept: () =>
        this.api.deleteOnDemandScanResult({ digest }).subscribe({
          next: () => {
            this.expand();
            this.loadScans();
          },
          error: (error) => this.log.error('The result could not be deleted.', { error }),
        }),
    });
  }

  private loadResult(digest: string) {
    this.api.getOnDemandScanResult({ digest }).subscribe({
      next: (result) => {
        if (this.inspectedDigest() === digest) {
          this.result.set(result);
        }
      },
      error: (error: unknown) => {
        // expired (TTL) or deleted elsewhere: back to the list
        if (error instanceof HttpErrorResponse && error.status === 404) {
          this.log.info('That result no longer exists (expired or deleted).', { toast: true });
        } else {
          this.log.error('The result could not be loaded.', { error });
        }
        this.expand();
      },
    });
  }
  // #endregion

  private problemDetail(error: unknown): string | undefined {
    if (error instanceof HttpErrorResponse) {
      const body = error.error as { detail?: string; title?: string } | null;
      return body?.detail ?? body?.title ?? undefined;
    }
    return undefined;
  }
}
