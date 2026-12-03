import { Directive, inject, input, TemplateRef } from '@angular/core';

import { ToolbarSubjectMode } from '@core/layout/toolbar/toolbar.types';

// the context of a subject template: $implicit is how it is drawn: 'full', 'compact' (the control narrower), or 'inline'
// (already inside a popover of the toolbar: a subject that opens its own popover draws its content in place instead;
// any other subject draws as 'full')
export interface PageToolbarSubjectContext {
  $implicit: Exclude<ToolbarSubjectMode, 'icon'> | 'inline';
}

// <ng-template appToolbarSubject caption="Image" icon="pi pi-box" let-mode> inside <app-page-toolbar>: what the page is
// about (the image of the SBOM page, the spec of the compliance). The toolbar draws its caption above it; collapsed all the
// way, it shows the icon (the caption as its tooltip) and the subject in a popover.
@Directive({
  selector: 'ng-template[appToolbarSubject]',
  standalone: true,
})
export class PageToolbarSubjectDirective {
  readonly caption = input.required<string>();
  // a full pi class, e.g. 'pi pi-box'
  readonly icon = input<string>('pi pi-bookmark');

  readonly template = inject<TemplateRef<PageToolbarSubjectContext>>(TemplateRef);

  static ngTemplateContextGuard(_dir: PageToolbarSubjectDirective, ctx: unknown): ctx is PageToolbarSubjectContext {
    return true;
  }
}

// <ng-template appToolbarFilter caption="Status" [changed]="..."> inside <app-page-toolbar>: a filter of the page, drawn
// by the toolbar as a group (its caption above it), in the row or in the Filters popover.
@Directive({
  selector: 'ng-template[appToolbarFilter]',
  standalone: true,
})
export class PageToolbarFilterDirective {
  readonly caption = input.required<string>();
  // muted text after the caption (e.g. "since 3 days ago")
  readonly hint = input<string | null>(null);
  // an info icon after the caption, opening this text (pinnable)
  readonly info = input<string | null>(null);
  // the filter differs from its default: what it is now, for the tooltip of the Filters badge (null: at its default)
  readonly changed = input<string | null>(null);
  // before or after the namespaces and the severities of the toolbar
  readonly position = input<'first' | 'last'>('last');

  readonly template = inject<TemplateRef<unknown>>(TemplateRef);
}
