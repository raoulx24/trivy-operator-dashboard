import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';

import { ConfirmationService } from '@openng/optimus-ui/api';
import { ConfirmDialogModule } from '@openng/optimus-ui/confirmdialog';

import { ImageUpdatesService } from '@api/services/image-updates.service';
import { ScanOnDemandService } from '@api/services/scan-on-demand.service';
import { ToolbarPanelDirective } from '@core/layout/toolbar/toolbar-panel.directive';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { injectLogger } from '@core/logging/inject-logger';
import { PersistenceService } from '@core/persistence/persistence.service';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';
import { SCAN_ON_DEMAND_WRITE_POLICY } from '@core/services/scan-on-demand-write-policy';
import { ImageUpdatesStateService } from '@core/state/image-updates-state.service';
import { PageToolbarFilterDirective } from '@shared/ui/page-toolbar/page-toolbar-slots.directive';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { PageToolbarAction } from '@shared/ui/page-toolbar/page-toolbar.types';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { SelectedDtosEvent } from '@shared/ui/trivy-table/trivy-table.types';
import { ImageTagHistoryComponent, ImageTagHistorySubject } from './image-tag-history/image-tag-history.component';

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
    ConfirmDialogModule,
    ImageTagHistoryComponent,
    PageToolbarComponent,
    PageToolbarFilterDirective,
    PillButtonComponent,
    SearchBoxComponent,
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
  private readonly newTab = inject(NewTabNavigationService);
  private readonly persistence = inject(PersistenceService);
  private readonly log = injectLogger('Image updates');

  private readonly settings = inject(MainAppInitService).backendSettingsDto;
  readonly isEnabled = computed(() => this.settings().isImageUpdatesEnabled);
  private readonly isScanOnDemandEnabled = computed(() => this.settings().isScanOnDemandEnabled);
  private readonly scanWritePolicy = inject(SCAN_ON_DEMAND_WRITE_POLICY);

  // the image updates, shared with the pills of the other pages (ImageUpdatesStateService)
  private readonly state = inject(ImageUpdatesStateService);
  readonly images = this.state.images;
  readonly isLoading = this.state.isLoading;
  readonly rows = computed<ImageUpdateRow[]>(() => {
    const isScanOnDemandEnabled = this.isScanOnDemandEnabled();
    // the column shows when scan on demand is on; its buttons work when this build may scan (not in the demo)
    return this.images().map((x) => toImageUpdateRow(x, isScanOnDemandEnabled && this.scanWritePolicy.isAllowed));
  });
  readonly columns = computed(() => imageUpdateColumns(this.isScanOnDemandEnabled()));

  // the search of the page (in the header of the table): the image (registry, repository, tag), the registry, the digest
  // and the namespaces. Another page can give a digest (/open-trivy-rep?page=image-updates&digest=...): the box then
  // starts with the full digest, and the search does the rest
  private readonly openedForDigest = !!(history.state as { digest?: string } | null)?.digest;
  readonly search = signal<string>((history.state as { digest?: string } | null)?.digest ?? '');
  // the two toggles, kept in the local storage; both off when another page opened this one for a digest (its image may
  // be one they hide, e.g. a pre-release from the Oldest running images widget, and the table would be empty), and
  // that is not saved (clearing the search brings the saved values back)
  // - hide skipped: hides the images skipped by design (the excluded ones: pre-releases, digest only,
  //   registry lists), which can show no update; keeps the checked, pending and failed ones; on by default
  // - updates only: only the images with something to update: a newer patch, minor or major tag, or the tag rebuilt
  //   upstream (a redeploy picks it up); on by default
  readonly hideSkipped = signal<boolean>(!this.openedForDigest && this.savedToggle(HIDE_SKIPPED_KEY, true));
  readonly updatesOnly = signal<boolean>(!this.openedForDigest && this.savedToggle(UPDATES_ONLY_KEY, true));
  // the rows the toggles keep (the "of" of the Showing chip of the table, when the search is on)
  readonly toggledRows = computed(() => {
    const hideSkipped = this.hideSkipped();
    const updatesOnly = this.updatesOnly();

    return hideSkipped || updatesOnly
      ? this.rows().filter(
          (x) =>
            (!hideSkipped || Number(x.status) !== STATUS_EXCLUDED) &&
            (!updatesOnly ||
              !!x.newerPatch ||
              !!x.newerMinor ||
              !!x.newerMajor ||
              Number(x.tagState) === TAG_STATE_MOVED),
        )
      : this.rows();
  });
  // the rows the search keeps; the rows are filtered, not copied (the same row objects in a shorter array)
  readonly visibleRows = computed(() => {
    const search = this.search().toLowerCase();
    const rows = this.toggledRows();

    return search
      ? rows.filter(
          (x) =>
            x.image.toLowerCase().includes(search) ||
            x.registry.toLowerCase().includes(search) ||
            x.digest.toLowerCase().includes(search) ||
            x.namespaceNames.some((n) => n.toLowerCase().includes(search)),
        )
      : rows;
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

  // the selected row (one): its tag history below the table; the row is looked up in the current rows (a reload makes new
  // row objects), and a row without a tag (digest only) has no history
  protected readonly selection = signal<SelectedDtosEvent<ImageUpdateRow>>({ selectedDtos: [], source: 'user' });
  protected readonly selectedSubject = computed<ImageTagHistorySubject | null>(() => {
    const key = this.selection().selectedDtos[0]?.imageAndDigest;
    const row = key ? this.rows().find((x) => x.imageAndDigest === key) : undefined;
    return row?.tag ? { registry: row.registry, repository: row.repository, tag: row.tag, digest: row.digest } : null;
  });

  // after a load the same image is selected again (its new row object), or the selection is cleared when it is gone
  private readonly reselect = effect(() => {
    const rows = this.rows();
    untracked(() => {
      const selected = this.selection().selectedDtos[0];
      if (!selected || rows.includes(selected)) {
        return;
      }
      const row = rows.find((x) => x.imageAndDigest === selected.imageAndDigest);
      this.selection.set({ selectedDtos: row ? [row] : [], source: 'user' });
    });
  });

  protected clearSelection() {
    this.selection.set({ selectedDtos: [], source: 'programmatic' });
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

  // the toolbar (in the nav bar): Check all again; the toggles are its filters (the search is in the header of the table)
  protected readonly toolbarActions: PageToolbarAction[] = [
    {
      id: 'checkAllAgain',
      label: 'Check all again',
      icon: 'pi pi-replay',
      title: 'Check every image again (registry calls)',
    },
  ];

  // the toggles that differ from their defaults, for the badge of the collapsed Filters button (null: both at default)
  protected readonly changedToggles = computed(() => {
    const changes = [
      ...(this.hideSkipped() ? [] : ['skipped shown']),
      ...(this.updatesOnly() ? [] : ['all images']),
    ];
    return changes.length ? changes.join(', ') : null;
  });

  protected onToolbarAction(action: string) {
    if (action === 'checkAllAgain') {
      this.confirmRebuild();
    }
  }

  // an empty search after the page was opened for a digest: the saved toggles apply again (they were off for the digest)
  onSearchChange(value: string) {
    this.search.set(value);

    // the digest lives in the history state, which a reload keeps: once the search is no longer the digest, it goes
    // (the other keys of the state, e.g. the router's navigation id, stay)
    const state = history.state as { digest?: string } | null;
    if (state?.digest && value !== state.digest) {
      const { digest: _digest, ...rest } = state;
      history.replaceState(rest, '');
    }

    if (!value && this.openedForDigest) {
      this.hideSkipped.set(this.savedToggle(HIDE_SKIPPED_KEY, true));
      this.updatesOnly.set(this.savedToggle(UPDATES_ONLY_KEY, true));
    }
  }

  load() {
    this.state.load();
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
          next: () => this.newTab.open(['/scan-on-demand']),
          error: (error: unknown) => {
            const body =
              error instanceof HttpErrorResponse ? (error.error as { detail?: string; title?: string } | null) : null;
            this.log.error(body?.detail ?? body?.title ?? 'The scan could not be submitted.', { error });
          },
        }),
    });
  }
}
