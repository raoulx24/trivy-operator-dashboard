import { BreakpointObserver } from '@angular/cdk/layout';
import { inject, Injectable, signal, TemplateRef } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';

import { ViewTransitionService } from '@core/motion/view-transition.service';

// The contextual part of the nav bar: the page that is on screen registers a template (see ToolbarDirective), the nav bar
// renders it. The template stays bound to the page that declared it, so the state remains in the page.
// A page can also register a panel (see ToolbarPanelDirective): more about the page (information, not controls), opened
// with the chevron at the end of the toolbar, over the page (the bar keeps its height, nothing is pushed down).
@Injectable({
  providedIn: 'root',
})
export class ToolbarService {
  // set on <html> while the panel opens or closes (styles.scss: the panel is named and animated only then)
  private static readonly panelTransitionClass = 'tod-toolbar-panel-vt';

  private readonly breakpoints = inject(BreakpointObserver);
  private readonly viewTransition = inject(ViewTransitionService);
  private readonly current = signal<TemplateRef<unknown> | null>(null);
  private readonly currentPanel = signal<TemplateRef<unknown> | null>(null);
  private readonly panelOpen = signal(false);

  readonly template = this.current.asReadonly();
  readonly panelTemplate = this.currentPanel.asReadonly();
  readonly isPanelOpen = this.panelOpen.asReadonly();

  // Below Tailwind's xl (1280px) the controls do not fit the nav bar: the page shows them collapsed (e.g. in a popover).
  readonly compact = toSignal(this.matches('(max-width: 1279.98px)'), { initialValue: false });

  register(template: TemplateRef<unknown>) {
    this.current.set(template);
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

  private setPanelOpen(open: boolean) {
    if (open && !this.currentPanel()) return;

    void this.viewTransition.run(() => this.panelOpen.set(open), ToolbarService.panelTransitionClass);
  }

  private matches(query: string) {
    return this.breakpoints.observe(query).pipe(map((state) => state.matches));
  }
}
