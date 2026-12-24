import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ButtonModule } from '@openng/optimus-ui/button';
import { TagModule } from '@openng/optimus-ui/tag';

import { HomeImageUpdateItemDto } from '@api/models/home-image-update-item-dto';
import { HomeService } from '@api/services/home.service';
import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '@shared/pipes/severity-name-by-id.pipe';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { NetworkFillComponent } from '@shared/ui/network-fill/network-fill.component';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { RowScrollerComponent } from '@shared/ui/row-scroller/row-scroller.component';

import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { HomeImageHistoryService } from '../home-pivot/home-image-history.service';
import { HomeSearchBoxComponent } from '../home-search-box/home-search-box.component';
import { HomeWidgetBase } from '../home-widget-base/home-widget.base';
import { HomeWidgetFrameComponent, HomeWidgetHelp } from '../home-widget-frame/home-widget-frame.component';
import { HomeWidgetState } from '../home-widget-placeholder/home-widget-placeholder.types';

// Image updates: the running images with a newer patch or minor tag in their registry, the ones with the most published
// fixes (of the selected severities) first. Expanded: a table of the same images and of the ones with only a newer major
// tag or rebuilt upstream, a text filter and the kinds shown (patch, minor, major, rebuilt); the filters are not persisted (see the
// home filters note). The image updates page has every image, also the ones not checked.
// Units: an image is a tag of a running digest; the reach is the digest's. "Published fix": a fixed version is listed
// for the vulnerability; it does not say that the newer tag carries it (a scan of the newer tag does, on the page).
// The coverage line says how many images were checked: the counts mean nothing without it (pre-releases, registries
// that cannot be reached).
@Component({
  selector: 'app-home-image-updates',
  standalone: true,
  imports: [
    PopoverDirective,
    ButtonModule,
    HomeSearchBoxComponent,
    HomeWidgetFrameComponent,
    IconComponent,
    NetworkFillComponent,
    NgTemplateOutlet,
    PillButtonComponent,
    RowScrollerComponent,
    SeverityCssStyleByIdPipe,
    SeverityNameByIdPipe,
    TagModule,
  ],
  templateUrl: './home-image-updates.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // a grid cell: wide content must wrap, not widen the cell
  host: { class: 'block min-w-0' },
})
export class HomeImageUpdatesComponent extends HomeWidgetBase {
  // the list is as tall as all its rows, and shrinks to the room of the widget
  protected readonly allRows = Number.MAX_SAFE_INTEGER;

  // images asked for (the server allows 500); the collapsed widget shows what fits and scrolls to the others (the expanded one, all); the counts are the real ones
  private static readonly limit = 500;

  // the height of an image row (the same for all, so the viewport is known): the name line and the tags line
  protected readonly rowHeight = 64;

  // the expanded widget: as tall as its row (the widgets stacked beside it), this at least
  protected readonly expandedMinHeight = 'min(30rem, 70vh)';

  private readonly homeService = inject(HomeService);
  private readonly imageHistory = inject(HomeImageHistoryService);

  hint = input<string>('');
  severities = input.required<number[]>();
  namespaces = input.required<string[]>();
  // changes (e.g. a counter) to reload with unchanged filters
  refresh = input<number>(0);

  protected readonly help: HomeWidgetHelp = {
    question: `Which <strong>running images have a newer patch or minor tag</strong> in their registry, and which of them are worth bumping first?`,
    goodToKnow: [
      `An image is <strong>one tag of a running digest</strong>; the workloads and namespaces are the digest's.`,
      `<strong>Published fix</strong>: a fixed version is listed for the vulnerability (selected severities). It does not mean the newer tag has it: scan the newer tag from the image updates page to see.`,
      `Newer tags have the <strong>same shape</strong> as the running one (1.29-alpine only compares with x.y-alpine).`,
      `<strong>Rebuilt upstream</strong>: the tag now points to another image; a redeploy picks it up.`,
      `<strong>Rescan pending</strong>: rebuilt upstream, but the newer build already runs here and the report of this image is from before it; its next scan tells whether it still runs (not counted as rebuilt until then).`,
      `<strong>Floating tags</strong> (latest, main, 2019-latest...) are checked for <strong>rebuilds only</strong> (every hour by default, not every 6 hours): they have no versions to compare.`,
      `<strong>Pre-releases</strong> (10.6.0-alpha.42, 2.0.0-rc1, 8.0.0-SNAPSHOT) are <strong>not checked</strong>, only counted in the coverage line.`,
    ],
    trickyBits: [
      `<strong>The "latest" problem</strong>: when an image is not pinned by digest (nginx:latest, not nginx:latest@sha256:...), Trivy pulls the tag from the registry when it scans. If the tag moved since the pod started, the report describes the registry's newest image, <strong>not the digest the workload runs</strong>: its vulnerabilities and digest drift away from what is running.`,
      `Version tags can move too (an image rebuilt for its base OS keeps its tag), only less often: a tag digest <strong>"Unchanged"</strong> means the tag still points to the scanned digest (not that the version is the newest).`,
    ],
    expanded: [
      `A table of the images with a newer patch, minor or major tag, or rebuilt upstream.`,
      `Search for image, registry or namespace; show or hide patch, minor, major and rebuilt (not kept when the page is reloaded).`,
    ],
    tips: [
      `The coverage line says how many images were checked, with a status; without it a zero could mean "not checked".`,
    ],
  };

  private readonly scope = computed(() => ({
    severities: this.severities(),
    namespaces: this.namespaces().length > 0 ? this.namespaces() : undefined,
    refresh: this.refresh(),
    localRefresh: this.localRefresh(),
  }));

  private readonly data = rxResource({
    params: this.scope,
    stream: ({ params }) =>
      this.homeService.getHomeImageUpdates({
        severities: params.severities,
        namespaces: params.namespaces,
        limit: HomeImageUpdatesComponent.limit,
      }),
  });

  protected readonly dto = computed(() => this.data.value());
  // the collapsed list: the images with a newer patch or minor tag (the server ranks them)
  protected readonly items = computed(() => (this.dto()?.items ?? []).filter((x) => !!x.newerPatch || !!x.newerMinor));
  protected readonly hasChecked = computed(() => (this.dto()?.checked ?? 0) > 0);

  // the expanded table: the kinds shown and a text filter (image, registry or namespace)
  protected readonly showPatch = signal(true);
  protected readonly showMinor = signal(true);
  protected readonly showMajor = signal(true);
  protected readonly showRebuilt = signal(true);
  protected readonly filterText = signal('');
  protected readonly expandedItems = computed(() => {
    const text = this.filterText().trim().toLowerCase();

    return (this.dto()?.items ?? []).filter(
      (x) =>
        ((this.showPatch() && !!x.newerPatch) ||
          (this.showMinor() && !!x.newerMinor) ||
          (this.showMajor() && !!x.newerMajor) ||
          (this.showRebuilt() && x.tagState === 'Moved')) &&
        (!text ||
          `${x.registry}/${x.repository}:${x.tag}`.toLowerCase().includes(text) ||
          x.namespaceNames.some((n) => n.toLowerCase().includes(text))),
    );
  });
  protected readonly noMatch = computed(() => (this.dto()?.items.length ?? 0) > 0 && this.expandedItems().length === 0);

  // e.g. "Checked 29 of 132 · 103 skipped · 0 failed · 0 pending" (skipped: not checked by design, see the page)
  protected readonly coverage = computed(() => {
    const dto = this.dto();
    if (!dto) {
      return '';
    }

    const parts = [`Checked ${dto.checked} of ${dto.total}`];
    if (dto.notChecked > 0) {
      parts.push(`${dto.notChecked} skipped`);
    }
    if (dto.failed > 0) {
      parts.push(`${dto.failed} failed`);
    }
    if (dto.pending > 0) {
      parts.push(`${dto.pending} pending`);
    }

    return parts.join(' · ');
  });

  protected readonly state = computed<HomeWidgetState>(() => {
    if (this.data.error()) {
      return { error: (this.data.error() as Error)?.message ?? 'request failed' };
    }

    const dto = this.dto();
    if (!dto) {
      return {};
    }

    return {
      isAvailable: dto.isAvailable,
      unavailableReason: dto.unavailableReason,
      summary: `${dto.withNewerPatch} images with a newer patch, ${dto.withNewerMinor} with a newer minor`,
    };
  });

  protected imageName(item: HomeImageUpdateItemDto): string {
    return `${item.repository}:${item.tag}`;
  }

  protected namespacesText(item: HomeImageUpdateItemDto): string {
    return item.namespaces === 1 ? item.namespaceNames[0] : `${item.namespaces} ns`;
  }

  // check A, as the expanded table says it: "Unchanged", not "Current" (it is about the tag's digest, not the version)
  protected tagStateLabel(item: HomeImageUpdateItemDto): string {
    if (item.tagState === 'Moved') {
      return item.awaitingRescan ? 'Rescan pending' : 'Rebuilt upstream';
    }
    return item.tagState === 'Current' ? 'Unchanged' : item.tagState;
  }

  protected fixesText(item: HomeImageUpdateItemDto): string {
    return item.fixPublished.length === 0
      ? 'No published fix in the selected severities'
      : 'Vulnerabilities with a published fix';
  }

  // the image updates page filtered on the image's digest, in a new tab (as every page the home widgets open)
  protected openPage(item: HomeImageUpdateItemDto): void {
    this.imageHistory.openImageUpdates(item.digest);
  }
}
