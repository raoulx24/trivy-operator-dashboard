import { BreakpointObserver } from '@angular/cdk/layout';
import { computed, inject, Injectable, signal, TemplateRef } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';

import { ViewTransitionService } from '@core/motion/view-transition.service';

import { ToolbarCollapseLevel, ToolbarMeasure, ToolbarSectionId, ToolbarSubjectMode } from './toolbar.types';

// The contextual part of the nav bar: the page that is on screen registers a template (see ToolbarDirective), the nav bar
// renders it. The template stays bound to the page that declared it, so the state remains in the page.
// A page can also register a panel (see ToolbarPanelDirective): more about the page (information, not controls), opened
// with the chevron at the end of the toolbar, over the page (the bar keeps its height, nothing is pushed down).
// The toolbar collapses step by step (ToolbarCollapseLevel), always in the same order, as far as the page needs to fit the
// bar (fit, fed by ToolbarFitDirective); below md it is collapsed all the way.
@Injectable({
  providedIn: 'root',
})
export class ToolbarService {
  // set on <html> while the panel opens or closes (styles.scss: the panel is named and animated only then)
  private static readonly panelTransitionClass = 'tod-toolbar-panel-vt';
  // a step back (wider) is taken only with this much room to spare, so the bar does not flip at the edge
  private static readonly expandMargin = 16;
  private static readonly sectionIds: ToolbarSectionId[] = ['wordmark', 'subject', 'filters', 'view', 'actions'];

  private readonly breakpoints = inject(BreakpointObserver);
  private readonly viewTransition = inject(ViewTransitionService);
  private readonly current = signal<TemplateRef<unknown> | null>(null);
  private readonly currentPanel = signal<TemplateRef<unknown> | null>(null);
  private readonly panelOpen = signal(false);
  private readonly fittedLevel = signal(ToolbarCollapseLevel.None);
  private readonly fitted = signal(false);
  // the widths seen for each section in each of its forms (see formOf), for the page on screen
  private widths = new Map<string, number>();

  readonly template = this.current.asReadonly();
  readonly panelTemplate = this.currentPanel.asReadonly();
  readonly isPanelOpen = this.panelOpen.asReadonly();

  // below md: everything collapsed, the name of the page hidden
  readonly isNarrow = toSignal(this.matches('(max-width: 767.98px)'), { initialValue: false });

  readonly collapseLevel = computed(() => (this.isNarrow() ? ToolbarCollapseLevel.SubjectIcon : this.fittedLevel()));
  // false while a new page toolbar is being fitted (the zone is hidden meanwhile, so the full toolbar does not flash)
  readonly isFitted = computed(() => this.isNarrow() || this.fitted());

  readonly isWordmarkHidden = computed(() => this.collapseLevel() >= ToolbarCollapseLevel.Wordmark);
  readonly areActionsCollapsed = computed(() => this.collapseLevel() >= ToolbarCollapseLevel.Actions);
  readonly areFiltersCollapsed = computed(() => this.collapseLevel() >= ToolbarCollapseLevel.Filters);
  readonly subjectMode = computed<ToolbarSubjectMode>(() => ToolbarService.subjectModeAt(this.collapseLevel()));

  register(template: TemplateRef<unknown>) {
    this.current.set(template);
    // a new page: fitted again from the full toolbar
    this.widths = new Map();
    this.fittedLevel.set(ToolbarCollapseLevel.None);
    this.fitted.set(false);
  }

  // only the owner clears it: when navigating, the next page may have registered already
  unregister(template: TemplateRef<unknown>) {
    if (this.current() === template) {
      this.current.set(null);
    }
  }

  registerPanel(template: TemplateRef<unknown>) {
    this.currentPanel.set(template);
  }

  // the panel of the page that leaves is closed with it (no animation: the page is going away)
  unregisterPanel(template: TemplateRef<unknown>) {
    if (this.currentPanel() === template) {
      this.currentPanel.set(null);
      this.panelOpen.set(false);
    }
  }

  togglePanel() {
    this.setPanelOpen(!this.panelOpen());
  }

  closePanel() {
    if (this.panelOpen()) {
      this.setPanelOpen(false);
    }
  }

  // Picks the level from what is on screen now. The widths of the sections are kept per form, so the width at another
  // level is the one now plus the differences of the sections that change form. A form not seen yet counts as 0 when
  // collapsing (the next measure corrects it: one step more) and as unchanged when expanding.
  fit(measure: ToolbarMeasure) {
    if (this.isNarrow() || !this.current()) return;

    const level = this.fittedLevel();
    const now = new Map<ToolbarSectionId, number>();
    for (const id of ToolbarService.sectionIds) {
      const width = measure.sections[id];
      if (width === undefined && id !== 'wordmark') continue; // not on this page

      now.set(id, width ?? 0);
      this.widths.set(ToolbarService.key(id, level), width ?? 0);
    }
    // the wordmark hidden: the logo stands in for it (measured once it is seen); until then, counted as nothing
    const hiddenWordmark = ToolbarService.key('wordmark', ToolbarCollapseLevel.Wordmark);
    if (!this.widths.has(hiddenWordmark)) this.widths.set(hiddenWordmark, 0);

    const needAt = (target: ToolbarCollapseLevel, unknownAsZero: boolean) => {
      let need = measure.need;
      for (const [id, width] of now) {
        const known = this.widths.get(ToolbarService.key(id, target));
        need += (known ?? (unknownAsZero ? 0 : width)) - width;
      }
      return need;
    };

    let next = level;
    if (measure.need > measure.room) {
      // collapse: the first level after this one that fits, else the last one
      next = ToolbarCollapseLevel.SubjectIcon;
      for (let candidate = level + 1; candidate <= ToolbarCollapseLevel.SubjectIcon; candidate++) {
        if (needAt(candidate, true) <= measure.room) {
          next = candidate;
          break;
        }
      }
    } else {
      // expand: the widest level that fits with room to spare
      for (let candidate = ToolbarCollapseLevel.None; candidate < level; candidate++) {
        if (needAt(candidate, false) <= measure.room - ToolbarService.expandMargin) {
          next = candidate;
          break;
        }
      }
    }

    if (next !== level) {
      this.fittedLevel.set(next);
    } else {
      this.fitted.set(true);
    }
  }

  private setPanelOpen(open: boolean) {
    if (open && !this.currentPanel()) return;

    void this.viewTransition.run(() => this.panelOpen.set(open), ToolbarService.panelTransitionClass);
  }

  private matches(query: string) {
    return this.breakpoints.observe(query).pipe(map((state) => state.matches));
  }

  // the key of the width of a section at a level: the levels that draw it the same share it
  private static key(id: ToolbarSectionId, level: ToolbarCollapseLevel): string {
    return `${id}:${ToolbarService.formOf(id, level)}`;
  }

  private static formOf(id: ToolbarSectionId, level: ToolbarCollapseLevel): string {
    switch (id) {
      case 'wordmark':
        return level >= ToolbarCollapseLevel.Wordmark ? 'hidden' : 'full';
      case 'actions':
        return level >= ToolbarCollapseLevel.Actions ? 'collapsed' : 'full';
      case 'filters':
      case 'view':
        return level >= ToolbarCollapseLevel.Filters ? 'collapsed' : 'full';
      case 'subject':
        return ToolbarService.subjectModeAt(level);
    }
  }

  private static subjectModeAt(level: ToolbarCollapseLevel): ToolbarSubjectMode {
    if (level >= ToolbarCollapseLevel.SubjectIcon) return 'icon';
    if (level >= ToolbarCollapseLevel.SubjectCompact) return 'compact';
    return 'full';
  }
}
