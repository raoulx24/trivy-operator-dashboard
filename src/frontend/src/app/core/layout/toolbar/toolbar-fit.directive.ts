import {
  afterNextRender,
  DestroyRef,
  Directive,
  effect,
  ElementRef,
  inject,
  Injector,
  NgZone,
  untracked,
} from '@angular/core';

import { ToolbarService } from './toolbar.service';
import { ToolbarMeasure, ToolbarSectionId } from './toolbar.types';

// On the start of the nav bar (menu, logo, wordmark, toolbar zone): measures the room it has and what it takes, and hands
// them to ToolbarService.fit, which picks how far the toolbar of the page collapses.
// - room: from the start to the right edge of the bar, minus the end of the bar (alerts, user, theme) and a gap;
// - need: from the start to the right edge of the toolbar zone (the zone does not shrink, so this is its full width);
// - the sections: the elements with data-toolbar-section="<id>" (the wordmark with the gap after it; when the wordmark is
//   hidden, the logo that stands in for it).
// Measured when the bar, the start, the end or the zone change size, and after each render that changed the level.
@Directive({
  selector: '[appToolbarFit]',
  standalone: true,
})
export class ToolbarFitDirective {
  // the gap of the start (gap-4) and the least room between the start and the end
  private static readonly gap = 16;

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly toolbar = inject(ToolbarService);
  private readonly zone = inject(NgZone);
  private readonly injector = inject(Injector);
  // measured in the next frame, not in the callback: a new level drawn inside the callback would resize what is observed
  // in the same frame ("ResizeObserver loop completed with undelivered notifications")
  private readonly observer = new ResizeObserver(() => this.scheduleMeasure());
  private observedZone: Element | null = null;
  private frame: number | null = null;

  constructor() {
    afterNextRender(() => {
      const bar = this.bar();
      this.observer.observe(this.host);
      if (bar !== this.host) this.observer.observe(bar);
      const end = this.end();
      if (end) this.observer.observe(end);
    });

    // a new page or a new level: measured again once it is drawn
    effect(() => {
      this.toolbar.template();
      this.toolbar.collapseLevel();
      untracked(() => afterNextRender(() => this.measure(), { injector: this.injector }));
    });

    inject(DestroyRef).onDestroy(() => {
      this.observer.disconnect();
      if (this.frame !== null) cancelAnimationFrame(this.frame);
    });
  }

  // several changes in one frame: measured once
  private scheduleMeasure() {
    if (this.frame !== null) return;

    this.frame = requestAnimationFrame(() => {
      this.frame = null;
      this.measure();
    });
  }

  private measure() {
    const zoneElement = this.host.querySelector('.tod-toolbar-zone');
    this.observeZone(zoneElement);
    if (!zoneElement) return;

    const bar = this.bar();
    const barStyle = getComputedStyle(bar);
    const start = this.host.getBoundingClientRect().left;
    const barRight =
      bar.getBoundingClientRect().right - parseFloat(barStyle.paddingRight) - parseFloat(barStyle.borderRightWidth);

    const sections: ToolbarMeasure['sections'] = {};
    // only what is shown; a section may have more than one element (the logo stands in for the wordmark when it is hidden)
    this.host.querySelectorAll<HTMLElement>('[data-toolbar-section]').forEach((element) => {
      if (element.offsetWidth === 0) return;
      const id = element.dataset['toolbarSection'] as ToolbarSectionId;
      sections[id] = (sections[id] ?? 0) + element.offsetWidth + (id === 'wordmark' ? ToolbarFitDirective.gap : 0);
    });

    const measure: ToolbarMeasure = {
      room: barRight - (this.end()?.offsetWidth ?? 0) - ToolbarFitDirective.gap - start,
      need: zoneElement.getBoundingClientRect().right - start,
      sections,
    };
    this.zone.run(() => this.toolbar.fit(measure));
  }

  // the zone comes and goes with the toolbar of the page
  private observeZone(zoneElement: Element | null) {
    if (zoneElement === this.observedZone) return;

    if (this.observedZone) this.observer.unobserve(this.observedZone);
    if (zoneElement) this.observer.observe(zoneElement);
    this.observedZone = zoneElement;
  }

  private bar(): HTMLElement {
    return this.host.closest<HTMLElement>('.p-menubar') ?? this.host.parentElement ?? this.host;
  }

  private end(): HTMLElement | null {
    return this.bar().querySelector<HTMLElement>('[data-toolbar-fit="end"]');
  }
}
