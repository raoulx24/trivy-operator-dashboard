import { afterNextRender, DestroyRef, Directive, inject, TemplateRef } from '@angular/core';

import { ToolbarService } from './toolbar.service';

// <ng-template appToolbarPanel> ... </ng-template> in a page: more about the page (information, not controls), shown
// under the nav bar when the chevron at the end of the toolbar is clicked. Registered after the render, removed (and
// closed) when the page is destroyed. Goes with an <ng-template appToolbar> of the same page.
@Directive({
  selector: 'ng-template[appToolbarPanel]',
  standalone: true,
})
export class ToolbarPanelDirective {
  constructor() {
    const template = inject<TemplateRef<unknown>>(TemplateRef);
    const toolbar = inject(ToolbarService);

    afterNextRender(() => toolbar.registerPanel(template));
    inject(DestroyRef).onDestroy(() => toolbar.unregisterPanel(template));
  }
}
