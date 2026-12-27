import { describe, expect, it } from 'vitest';

import { getSbomGroupName, getSbomLayerGroupName, sbomLayerTexts } from './generic-sbom.grouping';
import { sbomHiddenSeverityFields, sbomWorstSeverity } from './generic-sbom.severity';
import { GenericSbomReportDetailDto } from './generic-sbom.types';

const detail = (dto: Partial<GenericSbomReportDetailDto>, properties: Record<string, string> = {}) =>
  ({
    ...dto,
    properties: Object.entries(properties).map(([name, value]) => ({ name, value })),
  }) as GenericSbomReportDetailDto;

describe('the graph group of a package', () => {
  it.each([
    // one group per OS
    ['ubuntu', 'libssl3', undefined, 'ubuntu'],
    ['alpine', 'busybox', undefined, 'alpine'],
    ['nuget', 'Microsoft.Extensions.Logging', undefined, 'Microsoft.Extensions (nuget)'],
    ['dotnet-core', 'Serilog', undefined, 'Serilog (dotnet-core)'],
    ['gobinary', 'github.com/foo/bar', undefined, 'github.com/foo (gobinary)'],
    ['node-pkg', 'core', 'pkg:npm/%40angular/core@1.0', '@angular (node-pkg)'],
    ['jar', 'log4j-core', 'pkg:maven/org.apache/log4j-core@2.0', 'org.apache (jar)'],
    ['cargo', 'actix-web', undefined, 'actix (cargo)'],
    ['python-pkg', 'google_auth', undefined, 'google (python-pkg)'],
    // no group
    ['node-pkg', 'lodash', 'pkg:npm/lodash@1.0', ''],
    ['somethingelse', 'lodash', undefined, ''],
  ])('of type %s, %s (%s): "%s"', (pkgType, name, purl, group) => {
    expect(getSbomGroupName(detail({ name, purl }, { PkgType: pkgType }))).toBe(group);
  });

  it('is none without a type or a name', () => {
    expect(getSbomGroupName(detail({ name: 'lodash' }))).toBe('');
    expect(getSbomGroupName({ name: 'lodash' } as GenericSbomReportDetailDto)).toBe('');
    expect(getSbomGroupName(detail({}, { PkgType: 'nuget' }))).toBe('');
  });
});

describe('the image layer of a package', () => {
  it('is its digest, else its diff id, shortened', () => {
    const both = { LayerDiffID: 'sha256:ffffffffffffffff', LayerDigest: 'sha256:0123456789abcdef' };

    expect(getSbomLayerGroupName(detail({}, both))).toBe('layer 0123456789ab');
    expect(getSbomLayerGroupName(detail({}, { LayerDiffID: 'ffffffffffffffff' }))).toBe('layer ffffffffffff');
    expect(getSbomLayerGroupName(detail({}))).toBe('');
  });

  it('is searched by any of its values', () => {
    expect(sbomLayerTexts(detail({}, { PkgType: 'jar', LayerDigest: 'sha256:a', LayerDiffID: 'sha256:b' }))).toEqual([
      'sha256:a',
      'sha256:b',
    ]);
    expect(sbomLayerTexts({} as GenericSbomReportDetailDto)).toEqual([]);
  });
});

describe('the worst severity of a package', () => {
  const dto = detail({ criticalCount: 0, highCount: 2, mediumCount: 0, lowCount: 5, unknownCount: 1 });

  it('is the first one with vulnerabilities', () => {
    expect(sbomWorstSeverity(dto)).toBe(1);
    expect(sbomWorstSeverity(detail({ unknownCount: 1 }))).toBe(4);
    expect(sbomWorstSeverity(detail({ criticalCount: 0 }))).toBeNull();
    expect(sbomWorstSeverity(detail({}))).toBeNull();
  });

  it('is among the severities shown', () => {
    expect(sbomWorstSeverity(dto, new Set([0, 2, 3]))).toBe(3);
    expect(sbomWorstSeverity(dto, new Set())).toBeNull();
  });

  it('hides the columns of the severities not shown', () => {
    expect(sbomHiddenSeverityFields(new Set([0, 1]))).toEqual(['mediumCount', 'lowCount', 'unknownCount']);
    expect(sbomHiddenSeverityFields(null)).toEqual([]);
  });
});
