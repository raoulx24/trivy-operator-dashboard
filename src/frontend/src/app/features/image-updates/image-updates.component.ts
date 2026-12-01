import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';

import { ConfirmationService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { TagModule } from 'primeng/tag';

import { ImageUpdateInfoDto } from '@api/models/image-update-info-dto';
import { ImageUpdatesService } from '@api/services/image-updates.service';
import { ScanOnDemandService } from '@api/services/scan-on-demand.service';
import { injectLogger } from '@core/logging/inject-logger';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { PersistenceService } from '@core/persistence/persistence.service';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { ToolbarPanelDirective } from '@core/layout/toolbar/toolbar-panel.directive';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { PageToolbarAction } from '@shared/ui/page-toolbar/page-toolbar.types';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';

import {
  imageReference,
  imageUpdateColumns,
  ImageUpdateRow,
  SCAN_NEWER_FIELD,
  STATUS_EXCLUDED,
  TAG_STATE_MOVED,
  toImageUpdateRow,
} from './image-updates.constants';

// the report type a "scan newer tag" asks for: the vulnerabilities, when scan on demand allows them
const SCAN_NEWER_REPORT_TYPE = 'VulnerabilityReport';
// the local storage keys of the toggles
const HIDE_SKIPPED_KEY = 'imageUpdates.hideSkipped';
const UPDATES_ONLY_KEY = 'imageUpdates.updatesOnly';

// one table: the running images (the tags of the running digests of the namespaced vulnerability reports) with what
// their registry says: is the tag still on the running digest, and are there newer tags of the same shape
// "Check all again" asks the backend to check every image again (registry calls, so it is confirmed first); a row
// action scans the newest newer tag on demand and opens the scan on demand page, where the scan shows up
@Component({
  selector: 'app-image-updates',
  standalone: true,
  imports: [
    ButtonModule,
    ConfirmDialogModule,
    PageToolbarComponent,
    PillButtonComponent,
    TagModule,
    ToolbarDirective,
    ToolbarPanelDirective,
    TrivyTableComponent,
  ],
  providers: [ConfirmationService],
  templateUrl: './image-updates.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImageUpdatesComponent {
  private readonly api = inject(ImageUpdatesService);
  private readonly scanOnDemandApi = inject(ScanOnDemandService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly router = inject(Router);
  private readonly persistence = inject(PersistenceService);
  private readonly log = injectLogger('Image updates');

  private readonly settings = inject(MainAppInitService).backendSettingsDto;
  readonly isEnabled = computed(() => this.settings().isImageUpdatesEnabled);
  private readonly isScanOnDemandEnabled = computed(() => this.settings().isScanOnDemandEnabled);

  readonly images = signal<ImageUpdateInfoDto[]>([]);
  readonly isLoading = signal<boolean>(false);
  readonly rows = computed<ImageUpdateRow[]>(() => {
    const isScanOnDemandEnabled = this.isScanOnDemandEnabled();
    return this.images().map((x) => toImageUpdateRow(x, isScanOnDemandEnabled));
  });
  readonly columns = computed(() => imageUpdateColumns(this.isScanOnDemandEnabled()));

  // a digest given by another page (/open-trivy-rep?page=image-updates&digest=...): the table shows only its images (its
  // tags) until "Show all"; the rows are filtered, not copied (the same row objects in a shorter array)
  readonly digestFilter = signal<string | undefined>((history.state as { digest?: string } | null)?.digest || undefined);
  // the two toggles, kept in the local storage; both off when another page opened this one for a digest (its image may
  // be one they hide, e.g. a floating tag from the Oldest running images widget, and the table would be empty), and
  // that is not saved ("Show all" brings the saved values back)
  // - hide skipped: hides the images skipped by design (the excluded ones: floating tags, pre-releases, digest only,
  //   registry lists), which can show no update; keeps the checked, pending and failed ones; on by default
  // - updates only: only the images with something to update: a newer patch, minor or major tag, or the tag rebuilt
  //   upstream (a redeploy picks it up); off by default
  readonly hideSkipped = signal<boolean>(!this.digestFilter() && this.savedToggle(HIDE_SKIPPED_KEY, true));
  readonly updatesOnly = signal<boolean>(!this.digestFilter() && this.savedToggle(UPDATES_ONLY_KEY, false));
  readonly visibleRows = computed(() => {
    const digest = this.digestFilter();
    const hideSkipped = this.hideSkipped();
    const updatesOnly = this.updatesOnly();

    return digest || hideSkipped || updatesOnly
      ? this.rows().filter(
          (x) =>
            (!digest || x.digest === digest) &&
            (!hideSkipped || Number(x.status) !== STATUS_EXCLUDED) &&
            (!updatesOnly || !!x.newerPatch || !!x.newerMinor || !!x.newerMajor || Number(x.tagState) === TAG_STATE_MOVED),
        )
      : this.rows();
  });
  // e.g. sha256:4223122
  readonly shortDigestFilter = computed(() => {
    const digest = this.digestFilter() ?? '';
    const [algorithm, hex] = digest.includes(':') ? digest.split(':', 2) : ['', digest];
    return algorithm ? `${algorithm}:${hex.slice(0, 7)}` : hex.slice(0, 7);
  });

  // e.g. 132 images · 29 checked · 103 skipped · 0 failed · 0 pending: the numbers in the text color, the words muted
  readonly summary = computed<{ count: number; label: string }[]>(() => {
    const rows = this.rows();
    const count = (check: (row: ImageUpdateRow) => boolean) => rows.filter(check).length;
    const skipped = count((x) => Number(x.status) === STATUS_EXCLUDED);
    const failed = count((x) => Number(x.status) === 3);
    const pending = count((x) => Number(x.status) === 0);

    return [
      { count: rows.length, label: rows.length === 1 ? 'image' : 'images' },
      { count: rows.length - skipped - failed - pending, label: 'checked' },
      { count: skipped, label: 'skipped' },
      { count: failed, label: 'failed' },
      { count: pending, label: 'pending' },
    ];
  });

  constructor() {
    effect(() => {
      if (this.isEnabled()) {
        untracked(() => this.load());
      }
    });
  }

  // the skipped images are dimmed (seen when "Hide skipped" is off): they can show no update
  readonly isSkipped = (row: ImageUpdateRow): boolean => Number(row.status) === STATUS_EXCLUDED;

  private savedToggle(key: string, defaultValue: boolean): boolean {
    return this.persistence.getBoolean(key) ?? defaultValue;
  }

  toggleHideSkipped() {
    this.hideSkipped.set(!this.hideSkipped());
    this.persistence.setBoolean(HIDE_SKIPPED_KEY, this.hideSkipped());
  }

  toggleUpdatesOnly() {
    this.updatesOnly.set(!this.updatesOnly());
    this.persistence.setBoolean(UPDATES_ONLY_KEY, this.updatesOnly());
  }

  // back to the whole table: the saved toggles apply again (they were off for the digest)
  // the toolbar (in the nav bar): Check all again; the toggles and the digest are its filters
  protected readonly toolbarActions: PageToolbarAction[] = [
    { id: 'checkAllAgain', label: 'Check all again', icon: 'pi pi-replay', title: 'Check every image again (registry calls)' },
  ];

  // the filters that differ from their defaults (the badge of the compact Filters button)
  protected readonly changedToggles = computed(
    () => (this.hideSkipped() ? 0 : 1) + (this.updatesOnly() ? 1 : 0) + (this.digestFilter() ? 1 : 0),
  );

  protected onToolbarAction(action: string) {
    if (action === 'checkAllAgain') {
      this.confirmRebuild();
    }
  }

  clearDigestFilter() {
    this.digestFilter.set(undefined);
    this.hideSkipped.set(this.savedToggle(HIDE_SKIPPED_KEY, true));
    this.updatesOnly.set(this.savedToggle(UPDATES_ONLY_KEY, false));
  }

  load() {
    this.isLoading.set(this.images().length === 0);

    this.api.getImageUpdates().subscribe({
      next: (images) => {
        this.images.set(images);
        this.isLoading.set(false);
      },
      error: (error) => {
        this.isLoading.set(false);
        this.log.error('The image updates could not be loaded.', { error });
      },
    });
  }

  // every image is checked again on the next run of the backend (one processing interval at most)
  confirmRebuild() {
    this.confirmation.confirm({
      header: 'Check all images again',
      message:
        'Check every image against its registry again? The registry calls are spread over the next runs (request budget), so the results come in over a few minutes.',
      icon: 'pi pi-refresh',
      acceptButtonProps: { label: 'Check again' },
      rejectButtonProps: { label: 'Cancel', text: true },
      accept: () =>
        this.api.rebuildImageUpdates().subscribe({
          next: () => this.log.info('The images will be checked again in the next run.', { toast: true }),
          error: (error) => this.log.error('The check could not be requested.', { error }),
        }),
    });
  }

  onRowAction(event: { row: ImageUpdateRow; col: string }) {
    if (event.col === SCAN_NEWER_FIELD) {
      this.confirmScanNewer(event.row);
    }
  }

  // a scan of the newer tag answers "does the newer one fix anything?"; the scan shows up on the scan on demand page
  private confirmScanNewer(row: ImageUpdateRow) {
    if (row.isScanNewerDisabled || !row.scanNewerTag) {
      return;
    }

    const allowed = this.settings().scanOnDemandAllowedReportTypes ?? [];
    const types = allowed.includes(SCAN_NEWER_REPORT_TYPE) ? [SCAN_NEWER_REPORT_TYPE] : allowed;
    const image = imageReference(row, row.scanNewerTag);

    if (types.length === 0) {
      this.log.info('Scan on demand allows no report type.', { toast: true });
      return;
    }

    this.confirmation.confirm({
      header: 'Scan the newer tag',
      message: `Scan ${image} on demand? The scan on demand page opens in a new tab.`,
      icon: 'pi pi-search',
      acceptButtonProps: { label: 'Scan' },
      rejectButtonProps: { label: 'Cancel', text: true },
      accept: () =>
        this.scanOnDemandApi.submitOnDemandScan({ body: { image, reportTypes: types } }).subscribe({
          // in a new tab: this page stays as it is
          next: () => window.open(this.router.serializeUrl(this.router.createUrlTree(['/scan-on-demand'])), '_blank'),
          error: (error: unknown) => {
            const body = error instanceof HttpErrorResponse ? (error.error as { detail?: string; title?: string } | null) : null;
            this.log.error(body?.detail ?? body?.title ?? 'The scan could not be submitted.', { error });
          },
        }),
    });
  }
}
