import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';

import { HomeService } from '@api/services/home.service';
import { TagModule } from '@openng/optimus-ui/tag';
import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '@shared/pipes/severity-name-by-id.pipe';
import { NetworkFillComponent } from '@shared/ui/network-fill/network-fill.component';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SpanTimelineComponent } from '@shared/ui/span-timeline/span-timeline.component';
import { SpanTimelineRow, SpanTimelineTick } from '@shared/ui/span-timeline/span-timeline.types';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';
import { VulnerabilityChipsComponent } from '@shared/ui/vulnerability-chips/vulnerability-chips.component';
import { VulnerabilityDetailsButtonComponent } from '@shared/ui/vulnerability-chips/vulnerability-details-button.component';

import { IconComponent } from '@shared/ui/icon/icon.component';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { RowScrollerComponent } from '@shared/ui/row-scroller/row-scroller.component';
import { HomeImageLinksComponent } from '../home-pivot/home-image-links.component';
import { matchesFilter } from '../home-search-box/home-list-filter';
import { HomeSearchBoxComponent } from '../home-search-box/home-search-box.component';
import { HomeWidgetBase } from '../home-widget-base/home-widget.base';
import { HomeWidgetFrameComponent, HomeWidgetHelp } from '../home-widget-frame/home-widget-frame.component';
import { HomeWidgetState } from '../home-widget-placeholder/home-widget-placeholder.types';
import {
  GroupBy,
  SortBy,
  WaitGroup,
  sortWaitGroups,
  toWaitGroups,
  waitBucketOf,
  waitGroupDetails,
} from './home-fix-waiting.groups';

// the room of a character of a row label of the timeline (px, a rough size), to cut a label that does not fit
const LABEL_CHAR_WIDTH = 7;
const LABEL_PADDING = 16;

// Fix waiting time: the fixable active (vulnerability id, package) rows that run now, by how long their fix is known
// - the filters of the page (severities, namespaces) come as inputs; the window does not apply (it is the state now); a change
//   of them, or of refresh, reloads it
// - one request, the rows (up to the server limit) as the server sorts them (the longest known fix first); everything else is
//   computed here
// - collapsed: the longest wait and the ids, and the first ids as bars (a click on one
//   expands the widget, with that id selected)
// - expanded: all the entries as bars on a timeline (fix known since -> today), grouped by id, package or image and sorted by
//   wait or reach; the popover of a bar has its details
@Component({
  selector: 'app-home-fix-waiting',
  standalone: true,
  imports: [
    PopoverDirective,
    HomeImageLinksComponent,
    HomeSearchBoxComponent,
    HomeWidgetFrameComponent,
    IconComponent,
    NetworkFillComponent,
    NgTemplateOutlet,
    PillButtonComponent,
    RowScrollerComponent,
    SeverityCssStyleByIdPipe,
    SeverityNameByIdPipe,
    SpanTimelineComponent,
    TagModule,
    TrivyBoxComponent,
    VulnerabilityChipsComponent,
    VulnerabilityDetailsButtonComponent,
  ],
  templateUrl: './home-fix-waiting.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // a grid cell: wide content must not widen the cell
  host: { class: 'block min-w-0' },
})
export class HomeFixWaitingComponent extends HomeWidgetBase {
  // the list is as tall as all its rows, and shrinks to the room of the widget
  protected readonly allRows = Number.MAX_SAFE_INTEGER;

  // the server allows 500; the collapsed widget needs all the rows too (the longest wait is of all of them)
  private static readonly fetchLimit = 500;
  // the collapsed list: the ids that wait the longest, up to collapsedListLimit, the ones that do not fit
  // are scrolled to
  private static readonly collapsedListLimit = 10;

  // the help dialog of the frame (html): short, the important parts in bold
  protected readonly help: HomeWidgetHelp = {
    question: `Which <strong>vulnerabilities could I already fix</strong>, and for how long has the fix been waiting? The longest waits are the cheapest wins.`,
    goodToKnow: [
      `<strong>Fix known since</strong> is a lower bound of the wait (hence the ≥). A row without history has no date and goes last.`,
      `The color of a bar is the wait: under 7, 30 or 90 days, or longer. An id takes its longest waiting package.`,
      `Only active vulnerabilities with a fix, running now, in the severities and namespaces of the filter bar.`,
    ],
    expanded: [
      `Every id (up to 500) as a bar from the day its fix is known to today, on a log scale.`,
      `<strong>Group</strong> by id, package or image; <strong>sort</strong> by wait or by reach (images).`,
      `The popover of a bar has its packages, images and namespaces.`,
    ],
    tips: [
      `Collapsed: click one of the 3 longest waiting ids to expand on it.`,
    ],
  };

  // the expanded widget body is at least this tall, and grows with its row of the page; the timeline takes the rest of
  // the height (timelineHeight, measured) and its rows scroll in it
  protected readonly expandedMinHeight = 'min(30rem, 70vh)';
  private readonly timelineHost = viewChild<ElementRef<HTMLElement>>('timelineHost');
  protected readonly timelineHeight = signal<number | null>(null);
  protected readonly timelineTicks: SpanTimelineTick[] = [7, 30, 90, 180, 365, 730].map((value) => ({ value }));

  private readonly homeService = inject(HomeService);

  hint = input<string>('');
  severities = input.required<number[]>();
  namespaces = input.required<string[]>();
  // changes (e.g. a counter) to reload with unchanged filters
  refresh = input<number>(0);

  // a new object on any change, so the resource reloads; empty namespaces are not sent (the backend default applies)
  private readonly scope = computed(() => ({
    severities: this.severities(),
    namespaces: this.namespaces().length > 0 ? this.namespaces() : undefined,
    refresh: this.refresh(),
    localRefresh: this.localRefresh(),
  }));

  private readonly data = rxResource({
    params: this.scope,
    stream: ({ params }) =>
      this.homeService.getHomeFixWaiting({
        severities: params.severities,
        namespaces: params.namespaces,
        limit: HomeFixWaitingComponent.fetchLimit,
      }),
  });

  private readonly todayMs = Date.now();

  protected readonly allItems = computed(() => this.data.value()?.items ?? []);
  protected readonly totals = computed(() => this.data.value()?.totals);
  // the server sends at most fetchLimit rows: what is computed here is of those
  protected readonly partialLabel = computed(() => {
    const total = this.totals()?.activeVulnerabilities ?? 0;
    const shown = this.allItems().length;
    return total > shown ? `Computed on the first ${shown} of ${total} rows` : '';
  });

  // ---- the collapsed widget: the ids (all the rows), the longest wait first
  private readonly idGroups = computed(() => sortWaitGroups(toWaitGroups(this.allItems(), 'id', this.todayMs), 'wait'));
  protected readonly topGroups = computed(() => this.idGroups().slice(0, HomeFixWaitingComponent.collapsedListLimit));
  protected readonly longestDays = computed(() => this.idGroups()[0]?.days ?? null);
  protected readonly undatedIds = computed(() => this.idGroups().filter((x) => x.days === null).length);

  // ---- the expanded widget: the filter box, the grouping and the sort
  protected readonly filterText = signal('');
  protected readonly groupBy = signal<GroupBy>('id');
  protected readonly sortBy = signal<SortBy>('wait');
  // the selected row of the timeline (its key); set from a click on an id of the collapsed widget
  protected readonly selectedKey = signal<string | null>(null);

  private readonly items = computed(() =>
    this.allItems().filter((x) => matchesFilter(this.filterText(), x.vulnerabilityId, x.packageName)),
  );
  protected readonly noMatch = computed(
    () => this.filterText().trim().length > 0 && this.items().length === 0 && this.allItems().length > 0,
  );

  protected readonly groups = computed(() =>
    sortWaitGroups(toWaitGroups(this.items(), this.groupBy(), this.todayMs), this.sortBy()),
  );

  // the labels are cut to the room the grouping gives them (an image name is long: its end, the tag, is kept)
  protected readonly labelWidth = computed(() => ({ id: 520, package: 420, image: 660 })[this.groupBy()]);

  protected readonly timelineRows = computed<SpanTimelineRow[]>(() => {
    const maxChars = Math.floor((this.labelWidth() - LABEL_PADDING) / LABEL_CHAR_WIDTH);
    return this.groups().map((g) => ({
      id: g.key,
      label: this.cut(this.rowLabel(g), maxChars, this.groupBy() === 'image'),
      start: g.days ?? 0,
      // without a date there is no bar to draw (a bar at "today" would read as a wait of 0 days)
      color: g.days === null ? 'transparent' : waitBucketOf(g.days).color,
      valueLabel: this.daysLabel(g.days),
      details: waitGroupDetails(g),
    }));
  });

  // ---- the selected box: the selected entry; for an id also its detail (the installed versions and the workloads)
  protected readonly selectedGroup = computed(() => this.groups().find((g) => g.key === this.selectedKey()));
  protected readonly selectedKind = computed<GroupBy | undefined>(
    () => this.selectedGroup()?.key.split(':')[0] as GroupBy | undefined,
  );

  // a string, so a new list (a filter typed) does not ask for the same id again
  private readonly selectedDetailId = computed(() => {
    const group = this.selectedGroup();
    return this.isExpanded() && group?.key.startsWith('id:') ? group.name : undefined;
  });

  private readonly detailData = rxResource({
    params: () => {
      const id = this.selectedDetailId();
      return id ? { ...this.scope(), id } : undefined;
    },
    stream: ({ params }) =>
      this.homeService.getHomeFixWaitingDetailed({
        vulnerabilityId: params.id,
        severities: params.severities,
        namespaces: params.namespaces,
      }),
  });

  // the detail of the selected id, once it is the one that arrived (until then the box shows what the rows say)
  protected readonly selectedDetail = computed(() => {
    const item = this.detailData.value()?.item;
    const group = this.selectedGroup();
    return item && group && item.vulnerabilityId.toLowerCase() === group.name.toLowerCase() ? item : undefined;
  });

  // the images and the namespaces of the selected entry, sorted (those of its rows: the same as the detail of an id); an
  // image with its digests (those of its rows, for the update pill and the link to the image updates)
  protected readonly selectedImages = computed(() => {
    const group = this.selectedGroup();
    const digests = new Map<string, Set<string>>([...(group?.images ?? [])].map((x) => [x, new Set<string>()]));
    group?.rows.forEach((row) =>
      row.imageNames.forEach((name, i) => (row.imageDigests[i] ?? []).forEach((x) => digests.get(name)?.add(x))),
    );
    return [...digests.keys()].sort().map((name) => ({ name, digests: [...(digests.get(name) ?? [])] }));
  });
  protected readonly selectedNamespaces = computed(() => [...(this.selectedGroup()?.namespaces ?? [])].sort());

  // the packages of the selected entry: "glibc 2.35-0ubuntu3.6 → 3.7" (the installed versions only from the detail)
  protected readonly selectedFixes = computed(() => {
    const detail = this.selectedDetail();
    if (detail) {
      return detail.packages.map((p) => ({
        name: p.packageName,
        installed: p.installedVersions.join(', '),
        fixed: p.fixedVersion,
      }));
    }
    const rows = this.selectedGroup()?.rows ?? [];
    const seen = new Set<string>();
    return rows
      .filter((x) => !seen.has(x.packageKey) && !!seen.add(x.packageKey))
      .map((x) => ({ name: x.packageName, installed: '', fixed: x.fixedVersion ?? '?' }));
  });

  protected readonly state = computed<HomeWidgetState>(() => {
    if (this.data.error()) {
      return { error: (this.data.error() as Error)?.message ?? 'request failed' };
    }

    const dto = this.data.value();
    if (!dto) {
      return {};
    }

    const totals = dto.totals;
    return {
      isAvailable: dto.isAvailable,
      unavailableReason: dto.unavailableReason,
      summary:
        `${totals.vulnerabilityIds} ids, ${totals.activeVulnerabilities} rows (${this.allItems().length} read), ` +
        `${totals.images} images, ${totals.namespaces} ns`,
    };
  });

  constructor() {
    super();

    // the room of the timeline: its box without the padding (the box appears with the expanded widget)
    const destroyRef = inject(DestroyRef);
    const observer = new ResizeObserver((entries) => {
      const height = Math.floor(entries[0]?.contentRect.height ?? 0);
      // the border and padding of the box around the timeline are not for the rows
      this.timelineHeight.set(height > 18 ? height - 18 : null);
    });
    effect(() => {
      const element = this.timelineHost()?.nativeElement;
      observer.disconnect();
      if (element) {
        observer.observe(element);
      } else {
        this.timelineHeight.set(null);
      }
    });
    destroyRef.onDestroy(() => observer.disconnect());

    // expanded with nothing selected (the expand button): the first entry
    effect(() => {
      if (this.isExpanded()) {
        untracked(() => {
          if (!this.selectedKey()) {
            this.selectedKey.set(this.groups()[0]?.key ?? null);
          }
        });
      }
    });
  }

  // another grouping: its first entry is selected (the keys of the old one are not in it)
  protected setGroupBy(by: GroupBy): void {
    if (by !== this.groupBy()) {
      this.groupBy.set(by);
      this.selectedKey.set(this.groups()[0]?.key ?? null);
    }
  }

  // a click on an id of the collapsed widget: the timeline of the ids, with that one selected
  protected select(group: WaitGroup): void {
    this.groupBy.set('id');
    this.selectedKey.set(group.key);
    if (this.canExpand() && !this.isExpanded()) {
      this.toggleExpand();
    }
  }

  // the highest severity of the rows of an entry
  protected worstSeverity(g: WaitGroup): number {
    return Math.min(...g.rows.map((x) => x.severityId));
  }

  protected isKnownExploited(g: WaitGroup): boolean {
    return g.rows.some((x) => x.isKnownExploited);
  }

  // "≥ 94d", "no date"
  protected daysLabel(days: number | null): string {
    return days === null ? 'no date' : `≥ ${days}d`;
  }

  // the share of the bar of a collapsed row (linear, the longest is the whole track)
  protected barPercent(days: number | null): number {
    const longest = this.longestDays();
    return days === null || !longest ? 0 : Math.max(2, (days / longest) * 100);
  }

  protected bucketColor(days: number | null): string {
    return days === null ? 'transparent' : waitBucketOf(days).color;
  }

  // "CVE-2024-2961 · glibc", "CVE-2024-2961 · glibc +2", "openssl · 9 ids", "nginx:1.25 · 3 ids"
  protected rowLabel(g: WaitGroup): string {
    if (g.key.startsWith('id:')) {
      const packages = [...g.packages];
      return `${g.name} · ${packages[0] ?? ''}${packages.length > 1 ? ` +${packages.length - 1}` : ''}`;
    }
    return `${g.name} · ${g.ids.size} ${g.ids.size === 1 ? 'id' : 'ids'}`;
  }

  // a label that does not fit: its start ("…" at the end), or its end (for an image, whose tag is at the end)
  private cut(text: string, maxChars: number, keepEnd: boolean): string {
    if (text.length <= maxChars) {
      return text;
    }
    return keepEnd ? `…${text.slice(text.length - maxChars + 1)}` : `${text.slice(0, maxChars - 1)}…`;
  }
}
