import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from '@openng/optimus-ui/button';
import { SelectButtonModule } from '@openng/optimus-ui/selectbutton';
import { TagModule } from '@openng/optimus-ui/tag';
import { IconComponent } from '@shared/ui/icon/icon.component';

import { HomeBaseOsImageRowDto } from '@api/models/home-base-os-image-row-dto';
import { HomeBaseOsItemDto } from '@api/models/home-base-os-item-dto';
import { HomeService } from '@api/services/home.service';
import { EolRunwayComponent, eolRunwayHeight } from '@shared/ui/eol-runway/eol-runway.component';
import {
  EOL_RISK_DAYS,
  EOL_STATE_COLORS,
  EOL_STATE_LABELS,
  EOL_STATE_ORDER,
  eolRelative,
  eolStateOf,
  parseEolDay,
} from '@shared/ui/eol-runway/eol-runway.state';
import { EolRunwayItem, EolRunwayState } from '@shared/ui/eol-runway/eol-runway.types';
import { NetworkFillComponent } from '@shared/ui/network-fill/network-fill.component';
import { ChartTipDirective } from '@shared/ui/popover/chart-tip.directive';
import { PopoverService } from '@shared/ui/popover/popover.service';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';
import { TrivyTableDialogComponent } from '@shared/ui/trivy-table-dialog/trivy-table-dialog.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { HomeVtItemDirective } from '../home-motion/home-vt-item.directive';
import { HomeImageHistoryService } from '../home-pivot/home-image-history.service';
import { HomeImageLinksComponent } from '../home-pivot/home-image-links.component';
import { HomeWidgetBase } from '../home-widget-base/home-widget.base';
import { HomeWidgetFrameComponent, HomeWidgetHelp } from '../home-widget-frame/home-widget-frame.component';
import { HomeWidgetState } from '../home-widget-placeholder/home-widget-placeholder.types';

// the states of a cycle, with the colors, labels and order of the runway (and its legend)
const stateOptions = EOL_STATE_ORDER.map((value) => ({
  label: EOL_STATE_LABELS[value],
  value,
  color: EOL_STATE_COLORS[value],
}));

// a row of "Show all images": the image row of the server, with the state of its OS (as in the runway and the boxes);
// null for an OS without dates
type BaseOsImageTableRow = HomeBaseOsImageRowDto & { eolState: EolRunwayState | null };

// Base OS status: the EOL runway (one bar per OS cycle); while expanded, also a box per OS cycle (family + cycle) with
// its state as a tag, its dates, images and namespaces
// it loads by itself (a change of a filter, or of refresh, reloads it): the lists of images and namespaces are asked
// from the server only while expanded (the runway needs the counts only)
// expanded: the boxes of the states picked in the select button (default: EOL and risky; the runway has all the cycles)
// layout: three boxes per row; the runway takes two thirds of the last row; when one box is left over after the full
// rows (or there is only one), it sits beside the runway, on its left, else the runway has its row alone, on the left
@Component({
  selector: 'app-home-base-os',
  standalone: true,
  imports: [
    PopoverDirective,
    HomeImageLinksComponent,
    IconComponent,
    HomeWidgetFrameComponent,
    HomeVtItemDirective,
    EolRunwayComponent,
    ChartTipDirective,
    NetworkFillComponent,
    TrivyBoxComponent,
    NgTemplateOutlet,
    ButtonModule,
    FormsModule,
    SelectButtonModule,
    TagModule,
    TrivyTableDialogComponent,
  ],
  templateUrl: './home-base-os.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // a grid cell: wide content must scroll inside, not widen the cell
  host: { class: 'block min-w-0' },
})
export class HomeBaseOsComponent extends HomeWidgetBase {
  // the server allows 500
  private static readonly collapsedLimit = 1;
  private static readonly expandedLimit = 10;
  private static readonly columns = 3;
  // the namespaces named in the footer of a box; the pill counts the others
  private static readonly shownNamespaces = 2;

  private readonly homeService = inject(HomeService);
  private readonly imageHistory = inject(HomeImageHistoryService);
  protected readonly popover = inject(PopoverService);

  // the help dialog of the frame (html): short, the important parts in bold
  protected readonly help: HomeWidgetHelp = {
    question: `Which <strong>operating systems</strong> do my running images use, and how long will each still get fixes? So you can plan the upgrades before support ends.`,
    goodToKnow: [
      `<strong>EOL</strong>: end of life passed, no more fixes at all. <strong>Risky</strong>: EOL in less than ${EOL_RISK_DAYS} days. <strong>EOAS</strong>: active support ended, security fixes only.`,
      `The bar runs to the end of life; the dashed line is today. A <strong>hatched</strong> part is time already spent past EOL.`,
      `One row per OS cycle (Alpine 3.19 covers 3.19.0 and 3.19.1). Cycles without end of life data are not shown.`,
      `Needs the vulnerability reports and the end of life data enabled.`,
    ],
    expanded: [
      `A box per cycle in the picked states (default: EOL and Risky), with its images and namespaces.`,
      `<strong>Show all images</strong> lists every image with its OS and state, and <strong>ignores the namespaces filter</strong>.`,
    ],
  };

  protected readonly stateOptions = stateOptions;
  protected readonly selectedStates = signal<EolRunwayState[]>(['eol', 'risky']);

  hint = input<string>('');
  namespaces = input.required<string[]>();
  // "yyyy-MM-dd"
  today = input.required<string>();
  // changes (e.g. a counter) to reload with unchanged filters
  refresh = input<number>(0);

  // a new object on any change, so the resources reload; empty namespaces are not sent (the backend default applies)
  private readonly scope = computed(() => ({
    namespaces: this.namespaces().length > 0 ? this.namespaces() : undefined,
    refresh: this.refresh(),
    localRefresh: this.localRefresh(),
  }));

  private readonly collapsedData = rxResource({
    params: this.scope,
    stream: ({ params }) =>
      this.homeService.getHomeBaseOs({
        namespaces: params.namespaces,
        limit: HomeBaseOsComponent.collapsedLimit,
      }),
  });

  // idle (and empty) while collapsed
  private readonly expandedData = rxResource({
    params: () => (this.isExpanded() ? this.scope() : undefined),
    stream: ({ params }) =>
      this.homeService.getHomeBaseOs({
        namespaces: params.namespaces,
        limit: HomeBaseOsComponent.expandedLimit,
      }),
  });

  // "Show all images": the dialog with every running image per namespace; the data is asked only while it is open
  // (no filters: it is all of them)
  protected readonly showTheDialogMan = signal(false);

  private readonly allImagesData = rxResource({
    params: () => (this.showTheDialogMan() ? this.refresh() + this.localRefresh() : undefined),
    stream: () => this.homeService.getHomeBaseOsImages(),
  });

  protected readonly imageRows = computed<BaseOsImageTableRow[]>(() => {
    const today = parseEolDay(this.today());

    return (this.allImagesData.value()?.items ?? []).map((row) => {
      const eol = parseEolDay(row.osEolFrom);

      return {
        ...row,
        eolState: eol === undefined || today === undefined ? null : eolStateOf(eol, parseEolDay(row.osEoasFrom), today),
      };
    });
  });

  protected readonly imageColumns: TrivyTableColumn[] = [
    {
      field: 'osName',
      header: 'OS',
      isFilterable: true,
      autoFilter: true,
      isSortable: true,
      style: 'width: 10%',
      renderType: 'standard',
    },
    {
      field: 'osVersion',
      header: 'OS Version',
      isFilterable: true,
      isSortable: true,
      style: 'width: 10%',
      renderType: 'standard',
    },
    {
      field: 'eolState',
      header: 'State',
      isFilterable: true,
      isSortable: true,
      tagSet: 'eolState',
      style: 'width: 10%',
      renderType: 'tag',
    },
    {
      field: 'osEolFrom',
      header: 'EOL Date',
      isFilterable: false,
      isSortable: true,
      style: 'width: 10%',
      renderType: 'date',
    },
    {
      field: 'namespaceName',
      header: 'Namespace',
      isFilterable: true,
      isSortable: true,
      multiSelectType: 'namespaces',
      style: 'width: 15%',
      renderType: 'standard',
    },
    {
      field: 'imageRegistry',
      header: 'Registry',
      isFilterable: true,
      autoFilter: true,
      isSortable: true,
      style: 'width: 15%',
      renderType: 'standard',
    },
    {
      field: 'imageName',
      header: 'Image',
      isFilterable: true,
      isSortable: true,
      style: 'width: 20%',
      renderType: 'standard',
    },
    {
      field: 'imageTag',
      header: 'Tag',
      isFilterable: true,
      isSortable: true,
      style: 'width: 10%',
      renderType: 'standard',
    },
    {
      field: 'openReport',
      header: 'Report',
      isFilterable: false,
      isSortable: false,
      actionSvgIcon: 'security',
      actionTitle: 'Open the vulnerability report',
      style: 'width: 5rem; text-align: center;',
      renderType: 'action',
    },
  ];

  // the button of the report column: the same report, in a new tab, as the boxes open (a cluster scoped image has no
  // digest, so no report)
  protected onImageRowAction(event: { row: BaseOsImageTableRow; col: string }): void {
    if (event.col === 'openReport' && event.row.imageDigest) {
      this.openReport(event.row.imageDigest);
    }
  }

  // set when the lists of this expand were revealed; reset on collapse (so a reload by a filter does not scroll)
  private revealed = false;

  constructor() {
    super();

    // the lists arrived: after they are rendered the page may scroll to show the whole widget
    effect(() => {
      if (!this.isExpanded()) {
        this.revealed = false;
      } else if (this.expandedData.hasValue() && !this.revealed) {
        this.revealed = true;
        this.revealAfterRender();
      }
    });
  }

  // what is shown: the lists when they are there, else the counts only
  private readonly shown = computed(() =>
    this.isExpanded() && this.expandedData.hasValue() ? this.expandedData : this.collapsedData,
  );

  protected readonly cycles = computed(() => this.toEolRunwayItems(this.shown().value()?.items ?? []));

  // the boxes exist only with the lists, so only from the expanded data; the cycles in the picked states (a cycle
  // without dates has no state, so it is never picked)
  private readonly allBoxes = computed<HomeBaseOsItemDto[]>(() =>
    this.isExpanded() && this.expandedData.hasValue()
      ? (this.expandedData.value()?.items ?? [])
          .filter((item) => this.selectedStates().includes(this.stateOf(item) as EolRunwayState))
          // by the end of life date, the earliest (the ones already over) first; the same date: by name
          .sort(
            (a, b) =>
              (parseEolDay(a.eolFrom) ?? 0) - (parseEolDay(b.eolFrom) ?? 0) ||
              this.title(a).localeCompare(this.title(b), undefined, { numeric: true, sensitivity: 'base' }),
          )
      : [],
  );
  protected readonly hasBoxes = computed(() => this.allBoxes().length > 0);
  private readonly leftOver = computed(() => this.allBoxes().length % HomeBaseOsComponent.columns === 1);

  protected readonly boxes = computed(() => (this.leftOver() ? this.allBoxes().slice(0, -1) : this.allBoxes()));
  // the box beside the runway
  protected readonly besideBox = computed(() => (this.leftOver() ? this.allBoxes().at(-1) : undefined));

  // the empty cells of the grid (expanded only), filled with the network drawing; the boxes left on the last row, after
  // the full rows, are 0 (the runway is alone on its row), 1 (beside the runway, no gap) or 2 (a gap after them, and the
  // runway, which needs two cells, goes to the next row)
  private readonly lastRowBoxes = computed(() => this.allBoxes().length % HomeBaseOsComponent.columns);
  // after the boxes, in the last row of them; it spans the next row too, the cell beside the runway (one drawing, so
  // contiguous)
  protected readonly fillAfterBoxes = computed(() => this.isExpanded() && this.lastRowBoxes() > 1);
  // after the runway, when the boxes end on a full row (the runway is alone on its row)
  protected readonly fillAfterRunway = computed(() => this.isExpanded() && this.lastRowBoxes() === 0);

  // a new drawing on every creation of the widget (e.g. every visit of the home page), the same while it lives
  private readonly createdAt = new Date().toISOString();
  protected readonly fillSeedBoxes = `Base OS boxes ${this.createdAt}`;
  // the collapsed runway shows this many OS versions, the others scroll (the expanded one shows all of them)
  protected readonly runwayMaxHeight = eolRunwayHeight(9);
  protected readonly fillSeedRunway = `Base OS runway ${this.createdAt}`;
  protected readonly fillSeedBottom = `Base OS bottom ${this.createdAt}`;

  protected readonly state = computed<HomeWidgetState>(() => {
    const resource = this.shown();
    if (resource.error()) {
      return { error: (resource.error() as Error)?.message ?? 'request failed' };
    }

    const dto = resource.value();
    if (!dto) {
      return {};
    }

    return {
      isAvailable: dto.isAvailable,
      unavailableReason: dto.unavailableReason,
      summary:
        `${dto.items.length} OS versions; ${dto.items.filter((i) => i.isEol).length} end of life, ` +
        `${dto.items.filter((i) => i.status === 'Pending').length} pending` +
        (this.isExpanded() && this.expandedData.isLoading() ? ' (loading more...)' : ''),
    };
  });

  // the same states as the runway bars; none for a cycle without dates (pending, not applicable, error)
  protected stateOf(item: HomeBaseOsItemDto): EolRunwayState | undefined {
    const eol = parseEolDay(item.eolFrom);
    const today = parseEolDay(this.today());
    if (item.status !== 'Ok' || eol === undefined || today === undefined) return undefined;

    return eolStateOf(eol, parseEolDay(item.eoasFrom), today);
  }

  // the tag of the title: the state, in its color (the inverted text color is in the global styles, tod-state-tag-inverted)
  protected statusTag(item: HomeBaseOsItemDto): { label: string; style: Record<string, string> } | undefined {
    const state = this.stateOf(item);
    return state ? { label: EOL_STATE_LABELS[state], style: { background: EOL_STATE_COLORS[state] } } : undefined;
  }

  protected shownNamespaces(item: HomeBaseOsItemDto): string[] {
    return item.namespaceNames.slice(0, HomeBaseOsComponent.shownNamespaces);
  }

  // what the popover of the "+N" pill lists: the namespaces that were sent and are not in the footer, and how many
  // were not sent (the server caps the list)
  protected namespacesTipData(item: HomeBaseOsItemDto): { names: string[]; more: number } {
    return {
      names: item.namespaceNames.slice(HomeBaseOsComponent.shownNamespaces),
      more: Math.max(0, item.namespaces - item.namespaceNames.length),
    };
  }

  // the vulnerability report of the image, in a new tab
  // a click on a bar of the runway (collapsed) opens the details; nothing when it cannot expand
  protected expandOnClick(): void {
    if (this.canExpand()) {
      this.expand();
    }
  }

  protected openReport(digest: string): void {
    this.imageHistory.openReport(digest);
  }

  protected title(item: HomeBaseOsItemDto): string {
    return `${item.productLabel ?? item.family} ${item.version}`;
  }

  // the lines before the images: end of life and end of active support (with how far they are from "today", as in the
  // runway popover), the latest version of the cycle, what runs on it (the counts, as the lists below are capped)
  // the same lines in every box
  protected info(item: HomeBaseOsItemDto): string[] {
    const today = parseEolDay(this.today());
    // every line is always there; "n/a" when the cycle has no such date (e.g. no active support phase)
    const dated = (label: string, day?: string | null): string => {
      const ms = parseEolDay(day);
      return ms === undefined || today === undefined ? `${label}: n/a` : `${label}: ${day} (${eolRelative(ms, today)})`;
    };

    return [
      dated('End of life', item.eolFrom),
      dated('End of active support', item.eoasFrom),
      `Latest version: ${item.latestVersion ?? 'n/a'}`,
      `${item.images} images, ${item.namespaces} namespaces, ${item.workloads} workloads`,
    ];
  }

  // a state is picked or dropped: the boxes that stay glide to their places, the others fade in or out
  protected onStatesChange(states: EolRunwayState[] | null): void {
    this.animateItems(() => this.selectedStates.set(states ?? []));
  }

  // the lists are capped by the server; the counts are not
  protected moreImages(item: HomeBaseOsItemDto): number {
    return Math.max(0, item.images - item.imageDetails.length);
  }

  // the endpoint has a row per OS cycle, and so has the runway; rows without dates (pending, not applicable, error)
  // are left out
  private toEolRunwayItems(items: HomeBaseOsItemDto[]): EolRunwayItem[] {
    return items
      .filter((item) => item.status === 'Ok' && !!item.eolFrom)
      .map((item) => ({
        label: `${item.productLabel ?? item.family} ${item.version}`,
        eolFrom: item.eolFrom!,
        eoasFrom: item.eoasFrom,
        images: item.images,
      }));
  }
}
