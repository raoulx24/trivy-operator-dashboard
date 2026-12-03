// How far the toolbar of the page is collapsed to fit the nav bar; each step keeps the ones before it. The order is the
// same on every page; how far a page goes depends on the room it has (see ToolbarService.fit).
export enum ToolbarCollapseLevel {
  None = 0,
  // the wordmark of the app is hidden
  Wordmark = 1,
  // the actions go into one "Actions" menu (one action alone: an icon-only pill)
  Actions = 2,
  // the filters go into the "Filters" popover; the view becomes a small select
  Filters = 3,
  // the subject gets narrower (its template gets 'compact')
  SubjectCompact = 4,
  // the subject becomes an icon that opens it in a popover
  SubjectIcon = 5,
}

// the parts of the bar whose widths decide the level: an element with data-toolbar-section="<id>" (see ToolbarFitDirective)
export type ToolbarSectionId = 'wordmark' | 'subject' | 'filters' | 'view' | 'actions';

// how the subject is drawn at a level
export type ToolbarSubjectMode = 'full' | 'compact' | 'icon';

// what ToolbarFitDirective measured, in px
export interface ToolbarMeasure {
  // the room the start of the bar (menu, logo, wordmark, zone) may take
  room: number;
  // what the start of the bar takes now
  need: number;
  // the width of each section on screen (an absent one is not there at this level, or not on this page)
  sections: Partial<Record<ToolbarSectionId, number>>;
}
