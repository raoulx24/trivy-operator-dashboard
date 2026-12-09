import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  contentChild,
  contentChildren,
  effect,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';

import { MenuItem } from '@openng/optimus-ui/api';
import { ButtonModule } from '@openng/optimus-ui/button';
import { Menu, MenuModule } from '@openng/optimus-ui/menu';
import { MultiSelectModule } from '@openng/optimus-ui/multiselect';
import { Popover, PopoverModule } from '@openng/optimus-ui/popover';
import { SelectModule } from '@openng/optimus-ui/select';
import { SelectButtonModule } from '@openng/optimus-ui/selectbutton';
import { TieredMenuModule } from '@openng/optimus-ui/tieredmenu';

import { ToolbarService } from '@core/layout/toolbar/toolbar.service';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { SeverityUtils } from '@shared/utils/severity.utils';

import { PageToolbarFilterDirective, PageToolbarSubjectDirective } from './page-toolbar-slots.directive';
import {
  PageToolbarAction,
  pageToolbarDefaultSeverityIds,
  pageToolbarSeverities,
  PageToolbarSeverityOption,
  PageToolbarView,
} from './page-toolbar.types';

// The one toolbar of the pages, rendered in the nav bar (put it in an <ng-template appToolbar>). Its sections, always in
// this order:
// - the subject (<ng-template appToolbarSubject>): what the page is about, e.g. the image of the SBOM page, the spec of
//   the compliance;
// - the filters: the filters of the page marked first (<ng-template appToolbarFilter position="first">), the namespaces
//   and the severities (each optional), then the other filters of the page;
// - the view (data): a single choice of what the page shows;
// - the actions of the page (data), then the refresh.
// Each group has a muted caption on top (drawn here) and its control below (the style of the home bar). When the bar is
// short of room, the sections collapse in a fixed order (ToolbarService.collapseLevel): the actions into one "Actions"
// menu, the filters into a "Filters" popover (its badge counts the changed ones) and the view into a small select, the
// subject compact (its template gets 'compact' as $implicit) and then an icon opening it in a popover. Below md all of it
// (subject, filters, view, actions, refresh) is under one button, in one popover. (The search of a page is in the header
// of its table.)
// The overlays (selects, menus) go to the body; the popovers are closed by closeOnOutsideClick, not by Optimus (a click on
// such an overlay would count as an outside click).
@Component({
  selector: 'app-page-toolbar',
  standalone: true,
  imports: [
    FormsModule,
    NgTemplateOutlet,
    ButtonModule,
    MenuModule,
    MultiSelectModule,
    PillButtonComponent,
    PopoverDirective,
    PopoverModule,
    SelectButtonModule,
    SelectModule,
    TieredMenuModule,
  ],
  templateUrl: './page-toolbar.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:click)': 'closeOnOutsideClick($event)' },
})
export class PageToolbarComponent {
  // --- the subject and the filters of the page (templates inside the toolbar: see page-toolbar-slots.directive.ts) ---
  protected readonly subject = contentChild(PageToolbarSubjectDirective);
  private readonly pageFilters = contentChildren(PageToolbarFilterDirective);
  protected readonly firstFilters = computed(() => this.pageFilters().filter((x) => x.position() === 'first'));
  protected readonly lastFilters = computed(() => this.pageFilters().filter((x) => x.position() === 'last'));

  // --- the view (null: none) ---
  view = input<PageToolbarView | null>(null);
  viewValue = model<string | number | null>(null);
  // every pick, also of the option already chosen (e.g. the alerts: unfold the tree to that level again)
  viewPicked = output<string | number>();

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

  // how far the toolbar is collapsed (see ToolbarService.collapseLevel)
  private readonly toolbar = inject(ToolbarService);
  protected readonly subjectMode = this.toolbar.subjectMode;
  protected readonly areFiltersCollapsed = this.toolbar.areFiltersCollapsed;
  protected readonly areActionsCollapsed = this.toolbar.areActionsCollapsed;
  protected readonly isNarrow = this.toolbar.isNarrow;
  private readonly allPopover = viewChild<Popover>('allPopover');
  private readonly subjectPopover = viewChild<Popover>('subjectPopover');
  private readonly filtersPopover = viewChild<Popover>('filtersPopover');
  private readonly actionMenu = viewChild<Menu>('actionMenu');

  protected readonly severityOptions = computed<PageToolbarSeverityOption[]>(() => {
    const available = this.severityIdsAvailable();
    if (!available) return [];

    return pageToolbarSeverities
      .filter((x) => available.includes(x.value))
      .map((x) => ({ ...x, color: SeverityUtils.getCssColor(x.value) }));
  });

  // below md the view goes into the Filters popover
  protected readonly isViewInFilters = computed(() => !!this.view() && this.isNarrow());

  protected readonly hasFilters = computed(
    () =>
      this.namespaceOptions() !== null ||
      this.severityIdsAvailable() !== null ||
      this.pageFilters().length > 0 ||
      this.isViewInFilters(),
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
      ids.length === pageToolbarDefaultSeverityIds.length &&
      pageToolbarDefaultSeverityIds.every((id) => ids.includes(id));
    if (available && !isDefault) {
      const names = this.severityOptions()
        .filter((x) => this.severityIds().includes(x.value))
        .map((x) => x.label);
      changes.push(`Severities: ${names.join(', ')}`);
    }

    for (const filter of this.pageFilters()) {
      const changed = filter.changed();
      if (changed) {
        changes.push(`${filter.caption()}: ${changed}`);
      }
    }

    return changes;
  });

  protected readonly changedCount = computed(() => this.changedFilters().length);

  // event: a pick in the view (the select button tells every click; the select only a change)
  protected onViewPicked(value: string | number | null | undefined) {
    if (value === null || value === undefined) return;

    this.viewValue.set(value);
    this.viewPicked.emit(value);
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

  // event: the click on the pill (a menu action opens its menu under it)
  protected onActionClick(action: PageToolbarAction, event: MouseEvent) {
    if (action.items?.length) {
      this.actionMenuItems.set(
        action.items.map((item) => ({
          label: item.label,
          icon: item.icon,
          disabled: item.disabled,
          command: () => this.actionRequested.emit(item.id),
        })),
      );
      this.actionMenu()?.toggle(event);
      return;
    }

    this.actionRequested.emit(action.id);
  }

  // collapsed: an action alone (without a menu of its own) stays a pill, its icon only
  protected readonly singleAction = computed(() => {
    const actions = this.actions();
    return actions.length === 1 && !actions[0].items?.length ? actions[0] : null;
  });

  // collapsed: all the actions in one menu (a menu action as a submenu)
  protected readonly collapsedActionItems = computed<MenuItem[]>(() =>
    this.actions().map((action) => ({
      label: action.label,
      icon: action.icon,
      disabled: action.disabled,
      title: action.title,
      ...(action.items?.length
        ? {
            items: action.items.map((item) => ({
              label: item.label,
              icon: item.icon,
              disabled: item.disabled,
              command: () => this.actionRequested.emit(item.id),
            })),
          }
        : { command: () => this.actionRequested.emit(action.id) }),
    })),
  );

  constructor() {
    // the popovers are only for the collapsed forms
    effect(() => {
      if (!this.areFiltersCollapsed()) this.filtersPopover()?.hide();
    });
    effect(() => {
      if (this.subjectMode() !== 'icon') this.subjectPopover()?.hide();
    });
    effect(() => {
      if (!this.isNarrow()) this.allPopover()?.hide();
    });
  }

  // the refresh of the popover below md: the popover closes, as the page reloads
  // Optimus places a popover under its button and keeps it only just inside the screen: it is kept a margin (the one of
  // the panel of the toolbar) away from the left and right edges. Its arrow points at the left edge of the button (and
  // wanders off the button when the popover is moved): it is put at the center of the button
  protected keepInScreen(popover: Popover) {
    const element = popover.container;
    if (!element) return;
    const margin = 16;
    const screen = document.documentElement.clientWidth;
    const width = element.offsetWidth;
    const left = Math.min(Math.max(element.offsetLeft, margin), Math.max(margin, screen - width - margin));
    element.style.left = left + 'px';

    const target = popover.target as HTMLElement | null | undefined;
    if (!target) return;
    const rect = target.getBoundingClientRect();
    const center = rect.left + window.scrollX + rect.width / 2;
    const arrow = Math.min(Math.max(center - left, margin), Math.max(margin, width - margin));
    // the arrow is placed at (offset + this): the offset is a token of the theme
    element.style.setProperty('--p-popover-arrow-left', 'calc(' + arrow + 'px - var(--p-popover-arrow-offset))');
  }

  protected onRefreshInPopover() {
    this.allPopover()?.hide();
    this.refresh.emit();
  }

  // a click closes a popover unless it is in it, on its button or in an overlay opened from it (the panels of its selects,
  // a popover of the subject)
  protected closeOnOutsideClick(event: Event) {
    const target = event.target as Node | null;
    if (!target) {
      return;
    }
    for (const popover of [this.allPopover(), this.filtersPopover(), this.subjectPopover()]) {
      if (!popover?.overlayVisible) {
        continue;
      }
      const inside =
        popover.container?.contains(target) ||
        popover.target?.contains?.(target) ||
        (target instanceof Element && target.closest('.tod-home-filter-panel, .p-popover, .p-select-overlay'));
      if (!inside) {
        popover.hide();
      }
    }
  }
}
