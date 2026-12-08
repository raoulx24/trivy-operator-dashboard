import { GenericSbomReportDetailDto } from './generic-sbom.types';

/**
 * The worst severity a package has vulnerabilities of, as a severity id (0 critical ... 4 unknown); null when it has
 * none (no counts, or all of them 0). The graphs draw it as a badge in that severity's color.
 */
// visibleSeverityIds: only these severities count (the severities filter of the page); null: all of them
export function sbomWorstSeverity(
  dto: GenericSbomReportDetailDto,
  visibleSeverityIds: ReadonlySet<number> | null = null,
): number | null {
  const counts = [dto.criticalCount, dto.highCount, dto.mediumCount, dto.lowCount, dto.unknownCount];
  const worst = counts.findIndex(
    (x, severityId) => (x ?? 0) > 0 && (!visibleSeverityIds || visibleSeverityIds.has(severityId)),
  );

  return worst === -1 ? null : worst;
}

// the counter columns of the SBOM tables, by severity id
const SEVERITY_FIELDS = ['criticalCount', 'highCount', 'mediumCount', 'lowCount', 'unknownCount'];

// the counter columns of the severities not shown (see TrivyTableComponent.hiddenColumnFields); null: none hidden
export function sbomHiddenSeverityFields(visibleSeverityIds: ReadonlySet<number> | null): string[] {
  return visibleSeverityIds ? SEVERITY_FIELDS.filter((_, severityId) => !visibleSeverityIds.has(severityId)) : [];
}
