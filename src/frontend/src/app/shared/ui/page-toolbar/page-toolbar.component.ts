import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
  TemplateRef,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';

import { MenuItem } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { Menu, MenuModule } from 'primeng/menu';
import { MultiSelectModule } from 'primeng/multiselect';
import { Popover, PopoverModule } from 'primeng/popover';

import { ToolbarService } from '@core/layout/toolbar/toolbar.service';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SeverityUtils } from '@shared/utils/severity.utils';

import {
  PageToolbarAction,
  pageToolbarDefaultSeverityIds,
  PageToolbarSeverityOption,
  pageToolbarSeverities,
} from './page-toolbar.types';

// The toolbar of a page, rendered in the nav bar (put it in an <ng-template appToolbar>). From left to right:
// - the subject (optional template): what the page is about, e.g. the image of the SBOM page, the spec of the compliance;
// - the search (optional): free text, applied by the page (never persisted, never in the URL);
// - the filters: the namespaces and the severities (each optional) and the filters of the page (optional template);
// - the actions of the page, then the refresh.
// Wide: the groups in a row, each a muted caption on top and its control below (the style of the home bar). Compact
// (below xl, see ToolbarService): the filters go into a "Filters" popover (its badge counts the changed ones); the
// subject, the search, the actions and the refresh stay in the bar.
// The overlays (selects, menu) go to the body; the popover is closed by closeOnOutsideClick, not by PrimeNG (a click on
// such an overlay would count as an outside click).
@Component({
  selector: 'app-page-toolbar',
  standalone: true,
  imports: [
    FormsModule,
    NgTemplateOutlet,
    ButtonModule,
    IconFieldModule,
    InputIconModule,
    InputTextModule,
    MenuModule,
    MultiSelectModule,
    PillButtonComponent,
    PopoverModule,
  ],
  templateUrl: './page-toolbar.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:click)': 'closeOnOutsideClick($event)' },
})
export class PageToolbarComponent {
  // --- subject and extra filters (templates of the page) ---
  subject = input<TemplateRef<unknown> | null>(null);
  extraFilters = input<TemplateRef<unknown> | null>(null);
  // how many of the extra filters differ from their defaults (added to the badge of the compact "Filters" button)
  extraChangedCount = input<number>(0);

  // --- search ---
  isSearchVisible = input<boolean>(true);
  searchPlaceholder = input<string>('Search…');
  // what the search looks in, for the tooltip of the box
  searchTitle = input<string>('');
  search = model<string>('');

  // --- namespaces (null options: no namespaces group, e.g. cluster scoped reports) ---
  namespaceOptions = input<string[] | null>(null);
  namespaces = model<string[]>([]);

  // --- severities (null: no severities group) ---
  severityIdsAvailable = input<number[] | null>([0, 1, 2, 3, 4]);
  severityIds = model<number[]>([...pageToolbarDefaultSeverityIds]);

  // --- actions and refresh ---
  actions = input<PageToolbarAction[]>([]);
  isRefreshVisible = input<boolean>(true);
  actionRequested = output<string>();
  refresh = output<void>();

  // below xl the filters are collapsed into a popover (see ToolbarService)
  protected readonly compact = inject(ToolbarService).compact;
  private readonly filtersPopover = viewChild(Popover);
  private readonly actionMenu = viewChild<Menu>('actionMenu');

  protected readonly severityOptions = computed<PageToolbarSeverityOption[]>(() => {
    const available = this.severityIdsAvailable();
    if (!available) return [];

    return pageToolbarSeverities
      .filter((x) => available.includes(x.value))
      .map((x) => ({ ...x, color: SeverityUtils.getCssColor(x.value) }));
  });

  protected readonly hasFilters = computed(
    () => this.namespaceOptions() !== null || this.severityIdsAvailable() !== null || !!this.extraFilters(),
  );

  // the filters that differ from their defaults (all namespaces; critical and high, as on the home page), for the badge and
  // its tooltip
  protected readonly changedFilters = computed(() => {
    const changes: string[] = [];

    if (this.namespaceOptions() !== null && this.namespaces().length > 0) {
      changes.push(`Namespaces: ${this.namespaces().length}`);
    }

    const available = this.severityIdsAvailable();
    const ids = this.severityIds();
    const isDefault =
      ids.length === pageToolbarDefaultSeverityIds.length && pageToolbarDefaultSeverityIds.every((id) => ids.includes(id));
    if (available && !isDefault) {
      const names = this.severityOptions()
        .filter((x) => this.severityIds().includes(x.value))
        .map((x) => x.label);
      changes.push(`Severities: ${names.join(', ')}`);
    }

    return changes;
  });

  protected readonly changedCount = computed(() => this.changedFilters().length + this.extraChangedCount());

  // --- search box: typed text is applied after a short pause (the pages filter large lists) ---
  protected readonly searchText = linkedSignal(() => this.search());
  private searchTimer?: ReturnType<typeof setTimeout>;

  protected onSearchInput(value: string) {
    this.searchText.set(value);
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.search.set(value.trim()), 250);
  }

  protected onSearchEnter() {
    clearTimeout(this.searchTimer);
    this.search.set(this.searchText().trim());
  }

  protected clearSearch() {
    clearTimeout(this.searchTimer);
    this.searchText.set('');
    this.search.set('');
  }

  // --- severities: at least one stays selected; when the last one is unchecked, the select is put back ---
  protected readonly selectedSeverityIds = linkedSignal(() => this.severityIds());

  protected onSeverityIdsChange(value: number[] | null) {
    if (value && value.length > 0) {
      this.severityIds.set([...value].sort((a, b) => a - b));
    } else {
      this.selectedSeverityIds.set([...this.severityIds()]);
    }
  }

  // the names when there are up to two, else the count (all of them: "All")
  protected severitySummary(selected: { label: string }[] | null): string {
    if (!selected?.length) {
      return '';
    }
    if (selected.length >= this.severityOptions().length) {
      return 'All severities';
    }
    if (selected.length <= 2) {
      return selected.map((option) => option.label).join(', ');
    }
    return `${selected.length} severities`;
  }

  // --- actions ---
  protected readonly actionMenuItems = signal<MenuItem[]>([]);

  // anchor: the element the menu of a menu action opens under
  protected onActionClick(action: PageToolbarAction, anchor: HTMLElement) {
    if (action.items?.length) {
      this.actionMenuItems.set(
        action.items.map((item) => ({
          label: item.label,
          icon: item.icon,
          disabled: item.disabled,
          command: () => this.actionRequested.emit(item.id),
        })),
      );
      // the menu aligns to the currentTarget of the event it gets
      this.actionMenu()?.toggle({ currentTarget: anchor, target: anchor } as unknown as Event);
      return;
    }

    this.actionRequested.emit(action.id);
  }

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.searchTimer));

    // the popover is only for the compact bar
    effect(() => {
      if (!this.compact()) this.filtersPopover()?.hide();
    });
  }

  // a click closes the popover unless it is in it, on its button or in an overlay of its selects
  protected closeOnOutsideClick(event: Event) {
    const popover = this.filtersPopover();
    const target = event.target as Node | null;
    if (!popover?.overlayVisible || !target) {
      return;
    }
    const inside =
      popover.container?.contains(target) ||
      popover.target?.contains?.(target) ||
      (target instanceof Element && target.closest('.tod-home-filter-panel'));
    if (!inside) {
      popover.hide();
    }
  }
}
