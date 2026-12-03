// an action button of a page toolbar (after the filters, before the refresh)
export interface PageToolbarAction {
  // sent back by actionRequested (for a menu action: the id of the chosen item)
  id: string;
  label: string;
  icon: string;
  disabled?: boolean;
  // the tooltip (default: the label)
  title?: string;
  // a menu button (e.g. Export with its formats): the button opens the menu, an item sends its own id
  items?: PageToolbarMenuItem[];
}

export interface PageToolbarMenuItem {
  id: string;
  label: string;
  icon?: string;
  disabled?: boolean;
}

// a single choice of what the page shows (the levels of the alerts tree, the report of a scan result), not a filter: a
// select button, a small select when the filters are collapsed, in the Filters popover below md
export interface PageToolbarView {
  caption: string;
  options: PageToolbarViewOption[];
}

export interface PageToolbarViewOption {
  id: string | number;
  label: string;
  disabled?: boolean;
}

export interface PageToolbarSeverityOption {
  label: string;
  value: number;
  color: string;
}

// severity ids as the backend uses them (0 critical ... 4 unknown)
export const pageToolbarSeverities: { label: string; value: number }[] = [
  { label: 'Critical', value: 0 },
  { label: 'High', value: 1 },
  { label: 'Medium', value: 2 },
  { label: 'Low', value: 3 },
  { label: 'Unknown', value: 4 },
];

// the severities a page starts with (and comes back to when nothing is kept): critical and high, as on the home page
export const pageToolbarDefaultSeverityIds: number[] = [0, 1];
