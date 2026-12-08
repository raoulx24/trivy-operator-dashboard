import { ImageUpdateInfoDto } from '@api/models/image-update-info-dto';
import { TagListItem, TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

// the backend enums arrive as numbers (ImageUpdateStatus, ImageExclusionReason, TagDigestState, NewerTagState)
export const STATUS_EXCLUDED = 2;
const TAG_STATE_CURRENT = 1;
export const TAG_STATE_MOVED = 2;
const TAG_STATE_ERROR = 4;
const NEWER_STATE_PENDING = 0;
// a tag that is not a version (for the images not skipped: a floating tag, see isFloating)
const NEWER_STATE_NOT_COMPARABLE = 3;
const NEWER_STATE_ERROR = 4;
const NEWER_STATE_INCOMPLETE = 5;

const EXCLUSION_LABELS: Record<number, string> = {
  0: 'Registry denied',
  1: 'Registry not allowed',
  2: 'Floating tag',
  3: 'Digest only',
  4: 'Pre-release',
};

const EXCLUSION_TOOLTIPS: Record<number, string> = {
  0: 'The registry is in the deny list of the image updates settings.',
  1: 'The registry is not in the allow list of the image updates settings.',
  2: 'A tag that is not a version (latest, main, ...): Trivy pulls it again when it scans, so the report may describe the registry image, not the running one. It is not checked.',
  3: 'The image is referenced by digest only: there is no tag to compare with.',
  4: 'A pre-release version (alpha, beta, rc, preview, pre, dev, snapshot, nightly, canary): no newer tag has the same suffix, so the comparison would always say "none newer". It is not checked.',
};

export const SCAN_NEWER_FIELD = 'scanNewer';

// an image (a tag of a running digest) as a row of the table: the dto plus the derived columns
export interface ImageUpdateRow extends ImageUpdateInfoDto {
  // "registry/repository:tag|digest" for the image column
  imageAndDigest: string;
  // the full reference, for the dialogs
  image: string;
  // comma joined, for the 'array' column
  namespaceNamesText: string;
  // the check: the tag state, or why the image is not checked (a value of the imageUpdateCheck tag set)
  check: string;
  // the tags after the check: Floating for a floating tag
  checkTags: TagListItem[];
  newerTags: TagListItem[];
  // the newest tag to scan on demand: the patch, else the minor, else the major one
  scanNewerTag?: string;
  scanNewer: string;
  isScanNewerDisabled: boolean;
  // no tag (digest only): no history of the tag below the table, so the More info chevron is disabled
  isHistoryUnavailable: boolean;
}

// a floating tag (latest, main...): the newer tags check found it is not a version; a skipped image is not one (a
// pre-release is not comparable either), and a pending one is not known yet
export const isFloating = (dto: ImageUpdateInfoDto): boolean =>
  Number(dto.status) !== STATUS_EXCLUDED && Number(dto.newerTagState) === NEWER_STATE_NOT_COMPARABLE;

export const imageReference = (dto: ImageUpdateInfoDto, tag?: string | null): string =>
  `${dto.registry}/${dto.repository}${tag ? `:${tag}` : ''}`;

const checkLabel = (dto: ImageUpdateInfoDto): string => {
  if (Number(dto.status) === STATUS_EXCLUDED && dto.exclusionReason !== null && dto.exclusionReason !== undefined) {
    return EXCLUSION_LABELS[Number(dto.exclusionReason)] ?? 'Pending';
  }

  switch (Number(dto.tagState)) {
    case TAG_STATE_CURRENT:
      return 'Unchanged';
    case TAG_STATE_MOVED:
      return dto.awaitingRescan ? 'Rescan pending' : 'Rebuilt upstream';
    case TAG_STATE_ERROR:
      return 'Error';
    default:
      return 'Pending';
  }
};

// patch (primary), minor and major (secondary); the states without tags are shown as one tag
const newerTagItems = (dto: ImageUpdateInfoDto): TagListItem[] => {
  const items: TagListItem[] = [];

  if (dto.newerPatch) {
    items.push({ label: dto.newerPatch, isPrimary: true, tooltip: 'Newest patch' });
  }
  if (dto.newerMinor) {
    items.push({ label: dto.newerMinor, isPrimary: false, tooltip: 'Newest minor' });
  }
  if (dto.newerMajor) {
    items.push({ label: dto.newerMajor, isPrimary: false, tooltip: 'Newest major' });
  }

  switch (Number(dto.newerTagState)) {
    case NEWER_STATE_INCOMPLETE:
      items.push({
        label: 'incomplete',
        isPrimary: false,
        severity: 'warn',
        tooltip: 'The tag list was cut at MaxTagsPerRepository; newer tags may be past the cut.',
      });
      break;
    case NEWER_STATE_ERROR:
      items.push({ label: 'error', isPrimary: false, severity: 'danger', tooltip: dto.errorMessage ?? undefined });
      break;
    case NEWER_STATE_PENDING:
      if (Number(dto.status) !== STATUS_EXCLUDED) {
        items.push({ label: 'pending', isPrimary: false, tooltip: 'Not checked yet' });
      }
      break;
  }

  return items;
};

export const toImageUpdateRow = (dto: ImageUpdateInfoDto, isScanOnDemandEnabled: boolean): ImageUpdateRow => {
  const scanNewerTag = dto.newerPatch ?? dto.newerMinor ?? dto.newerMajor ?? undefined;
  const check = checkLabel(dto);
  const exclusionTooltip =
    Number(dto.status) === STATUS_EXCLUDED ? EXCLUSION_TOOLTIPS[Number(dto.exclusionReason)] : undefined;

  return {
    ...dto,
    image: imageReference(dto, dto.tag),
    imageAndDigest: `${imageReference(dto, dto.tag)}|${dto.digest}`,
    namespaceNamesText: dto.namespaceNames.join(', '),
    check,
    checkTags: isFloating(dto)
      ? [
          {
            label: 'Floating',
            isPrimary: false,
            tooltip:
              'A floating tag (not a version: latest, main...): it is expected to move, so mind its rebuilds (the Rebuilds column, the history of a selected row)',
          },
        ]
      : [],
    // an excluded image has no error; its reason goes in the message column
    errorMessage: dto.errorMessage ?? exclusionTooltip,
    newerTags: newerTagItems(dto),
    scanNewerTag,
    scanNewer: '',
    isScanNewerDisabled: !isScanOnDemandEnabled || !scanNewerTag,
    isHistoryUnavailable: !dto.tag,
  };
};

export const imageUpdateColumns = (isScanOnDemandEnabled: boolean): TrivyTableColumn[] => [
  {
    field: 'imageAndDigest',
    header: 'Image',
    isFilterable: true,
    isSortable: true,
    style: 'white-space: nowrap; text-overflow: ellipsis; overflow: hidden; min-width: 18rem;',
    renderType: 'imageFullAndDigest',
  },
  {
    field: 'namespaceNamesText',
    header: 'Namespaces',
    isFilterable: true,
    isSortable: true,
    multiSelectType: 'namespacesArrays',
    style: 'width: 12rem; max-width: 12rem;',
    renderType: 'array',
  },
  {
    field: 'workloads',
    header: 'Workloads',
    isFilterable: false,
    isSortable: true,
    style: 'width: 7rem; max-width: 7rem; text-align: right;',
    renderType: 'standard',
  },
  {
    field: 'check',
    header: 'Tag digest',
    isFilterable: true,
    isSortable: true,
    tagSet: 'imageUpdateCheck',
    style: 'width: 15rem; max-width: 15rem;',
    renderType: 'tag',
    extraFields: ['checkTags'],
  },
  {
    // the rebuilds of the tag in the digest lifetimes range; empty without digest lifetimes
    field: 'rebuilds',
    header: 'Rebuilds',
    isFilterable: false,
    isSortable: true,
    style: 'width: 7rem; max-width: 7rem;',
    renderType: 'countTag',
  },
  {
    field: 'lastRebuildAt',
    header: 'Last rebuild',
    isFilterable: false,
    isSortable: true,
    style: 'width: 140px; max-width: 140px;',
    renderType: 'dateTime',
  },
  {
    field: 'tag',
    header: 'Current tag',
    isFilterable: true,
    isSortable: true,
    style: 'width: 9rem; max-width: 9rem; white-space: nowrap; text-overflow: ellipsis; overflow: hidden;',
    renderType: 'standard',
  },
  {
    field: 'newerTags',
    header: 'Newer tags',
    isFilterable: false,
    isSortable: false,
    style: 'min-width: 14rem;',
    renderType: 'tagList',
  },
  {
    field: 'checkedAt',
    header: 'Checked',
    isFilterable: false,
    isSortable: true,
    style: 'width: 140px; max-width: 140px;',
    renderType: 'dateTime',
  },
  {
    field: 'errorMessage',
    header: 'Message',
    isFilterable: true,
    isSortable: false,
    style: 'white-space: nowrap; text-overflow: ellipsis; overflow: hidden; min-width: 12rem;',
    renderType: 'standard',
  },
  {
    // whether the history of the tag is shown below the table (the row selected); the click on the row toggles it
    field: 'moreInfo',
    header: 'More info',
    isFilterable: false,
    isSortable: false,
    actionDisabledField: 'isHistoryUnavailable',
    style: 'width: 6.5rem; max-width: 6.5rem; text-align: center;',
    renderType: 'selectionChevron',
  },
  ...(isScanOnDemandEnabled
    ? [
        {
          // scans the newest newer tag (patch, else minor, else major) on demand
          field: SCAN_NEWER_FIELD,
          header: 'Scan newer',
          isFilterable: false,
          isSortable: false,
          actionIcon: 'pi pi-search',
          isActionRounded: true,
          actionDisabledField: 'isScanNewerDisabled',
          style: 'width: 6.5rem; max-width: 6.5rem; text-align: center;',
          renderType: 'action',
        } satisfies TrivyTableColumn,
      ]
    : []),
];
