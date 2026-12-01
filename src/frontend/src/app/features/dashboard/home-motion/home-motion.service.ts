import { Injectable, inject } from '@angular/core';

import { ViewTransitionService } from '@core/motion/view-transition.service';

// what animates: 'widget' = a widget expands or collapses (the widgets are named, see HomeWidgetGroupDirective);
// 'items' = the things inside a widget change (the ones marked with appHomeVtItem are named)
export type HomeMotionKind = 'widget' | 'items';

// set on <html> while a transition of that kind runs; styles.scss gives the names, the duration and the easing
const transitionClasses: Record<HomeMotionKind, string> = {
  widget: 'tod-widget-vt',
  items: 'tod-items-vt',
};

// the animation of the home page: a change of the page (the signal update that moves things around) run as a view
// transition (see ViewTransitionService)
// provided by the dashboard (one per visit of the home page), used by the widget groups and, through HomeWidgetBase,
// by every widget
@Injectable()
export class HomeMotionService {
  private readonly viewTransition = inject(ViewTransitionService);

  private transitionEnd: Promise<void> = Promise.resolve();

  run(change: () => void, kind: HomeMotionKind): void {
    this.transitionEnd = this.viewTransition.run(change, transitionClasses[kind]);
  }

  // resolves when the running animation is over (at once when there is none): a scroll made before it would be hidden
  // under the animation and then jump
  whenSettled(): Promise<void> {
    return this.transitionEnd;
  }
}
