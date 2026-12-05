import { TagSetName } from './trivy-table-tag-sets';

export interface MultiHeaderAction {
  label: string;
  enabledIfRowSelected?: boolean;
  enabledIfDataLoaded?: boolean;
  icon?: string;
  specialAction?: 'Go to Detailed \u29C9' | 'Clear Selection' | 'Clear Sort/Filters' | 'Collapse All';
  // the actions with the same menu are one pill with that label, opening a menu of them (e.g. 'Export' with its formats)
  menu?: string;
}

export interface Column {
  field: string;
  header: string;
  customExportHeader?: string;
}

export interface ExportColumn {
  title: string;
  dataKey: string;
}

export interface TrivyTableColumn extends Column {
  isSortable: boolean;
  isSortIconVisible?: boolean;
  isFilterable: boolean;
  // pill pinned to the right edge of the cell, shown only when the count is above 1; multiplier adds the 'x' (3x)
  // do not use on cells that lay out their own right edge (flex justify-end / space-between), like 'severityValue'
  // and 'severityMultiTags', nor on cells that bring their own corner pill, like 'array' and 'arrayTags'
  cornerCounter?: { field: string; multiplier?: boolean };
  style: string;
  // legacy filter selector: still honored ('booleans' is an alias of tagSet 'boolean'); new columns use tagSet
  multiSelectType?: 'none' | 'namespaces' | 'severities' | 'booleans' | 'namespacesArrays' | 'arrayValues';
  // value -> label/colour mapping, drives the 'tag' render type and the multiselect filter of the column
  tagSet?: TagSetName;
  // with isFilterable: the filter is a multiselect of the distinct values of the column in the data (exact values, no
  // splitting); ignored when tagSet or multiSelectType is set
  autoFilter?: boolean;
  // 'action' only: an icon on the button; without a label (extraFields[0]) it is an icon-only button
  actionIcon?: string;
  // 'action' only: a round button (for an icon-only one)
  isActionRounded?: boolean;
  // 'action' only: the row field that holds the icon of that row's button; takes precedence over actionIcon
  actionIconField?: string;
  // 'action' only: an svg icon of assets/icons (app-icon, e.g. the menu icon of the page the button opens) instead of a
  // PrimeNG icon; takes precedence over actionIcon and actionIconField
  actionSvgIcon?: string;
  // 'action' only: the tooltip (title) of the button, e.g. "Open the vulnerability report"
  actionTitle?: string;
  // 'action' and 'selectionChevron': the boolean row field that disables that row's button
  actionDisabledField?: string;
  // 'imageNameTag' only: the boolean field of the row that adds the EOSL tag
  eoslField?: string;
  // 'imageNameTag' only: adds a KEV/EUVD tag when any vulnerability of the row (its details) is listed there
  isExploitedTagVisible?: boolean;
  // 'imageNameTag' only: adds an "Update" tag when the image (the digest field of the row) has a newer version
  isImageUpdateTagVisible?: boolean;
  renderType:
    | 'standard'
    // the tag of the value in tagSet; extraFields[0] (optional): a row field with a TagListItem[], tags drawn after it
    | 'tag'
    | 'severityBadge'
    | 'severityMultiTags'
    | 'severityValue'
    | 'imageNameTag'
    | 'link'
    | 'date'
    | 'dateTime'
    | 'eosl'
    | 'semaphore'
    | 'multiline'
    | 'action'
    | 'boolean'
    | 'unPascalCase'
    | 'compareStacked'
    | 'counter'
    | 'miniChart'
    | 'severityDifValue'
    | 'doubleStackedSpans'
    | 'doubleSeverityDifValue'
    | 'imageFullAndDigest'
    | 'severityStackedBadge'
    | 'dateTimeStacked'
    | 'compareDateStacked'
    | 'array'
    | 'arrayTags'
    | 'vulnerabilityId'
    | 'tagList'
    // the field's text, after the tags of the row field named by extraFields[0] (a TagListItem[])
    | 'tagsAndText'
    // a number as a tag, on the right: an info tag when above 0, a secondary "--" for 0 or none
    | 'countTag'
    // a raised chevron button telling whether the row is selected (down: not selected, up: selected), for a page that
    // shows more of the selected row below the table; a click on it toggles the selection of the row, like a click on the row
    | 'selectionChevron';
    extraFields?: string[];
}

// 'tagList' render type - the row field holds a TagListItem[], one tag each (primary or secondary)
export interface TagListItem {
  label: string;
  isPrimary: boolean;
  tooltip?: string;
  // a PrimeNG tag severity; wins over isPrimary (e.g. 'warn' for a tag that flags something)
  severity?: 'success' | 'info' | 'warn' | 'danger' | 'secondary' | 'contrast';
}

// 'vulnerabilityId' render type - the tags under the id; a click emits rowActionRequested with the source as action
// 'exploited' - CISA KEV and/or ENISA EUVD
export type VulnerabilityTagSource = 'cveDetails' | 'exploited' | 'epss';

export interface VulnerabilityTag {
  source: VulnerabilityTagSource;
  label: string;
}

export interface TrivyTableExpandRowData<TData> {
  rowKey: TData;
  colStyles: { [klass: string]: any }[];
  headerDef?: {
    label: string;
    class?: string;
  }[];
  details: {
    label: string;
    class?: string;
    buttonLink?: string;
    badge?: string;
    // the PrimeNG icon class of the badge, e.g. 'pi pi-exclamation-circle'
    badgeIcon?: string;
    // a text button with its own click handler (buttonLink always opens the row's details dialog)
    actionButton?: { label: string; icon?: string; onClick: () => void };
    localTime?: string;
    cron?: string;
    url?: {
      text: string;
      link: string;
    };
  }[][];
}

export interface SelectedDtosEvent<TData> {
  selectedDtos: TData[];
  source: 'user' | 'programmatic';
}
