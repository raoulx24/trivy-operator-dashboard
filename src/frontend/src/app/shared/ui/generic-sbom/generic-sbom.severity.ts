import { GenericSbomReportDetailDto } from './generic-sbom.types';

/**
 * The worst severity a package has vulnerabilities of, as a severity id (0 critical ... 4 unknown); null when it has
 * none (no counts, or all of them 0). The graphs draw it as a badge in that severity's color.
 */
export function sbomWorstSeverity(dto: GenericSbomReportDetailDto): number | null {
  const counts = [dto.criticalCount, dto.highCount, dto.mediumCount, dto.lowCount, dto.unknownCount];
  const worst = counts.findIndex((x) => (x ?? 0) > 0);

  return worst === -1 ? null : worst;
}
