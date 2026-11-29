import { PurlPartsPipe } from '@shared/pipes/purl-parts.pipe';

import { GenericSbomReportDetailDto } from './generic-sbom.types';

const purlParts = new PurlPartsPipe();

/** How a package type is grouped in the graph: the group name (without the type suffix), or undefined for "no group". */
type Grouper = (dto: GenericSbomReportDetailDto) => string | undefined;

/** The first `count` segments of a name, split by `separator`. */
const firstSegments = (name: string | undefined, separator: string, count: number): string | undefined =>
  name?.split(separator).slice(0, count).join(separator) || undefined;

const byDottedPrefix: Grouper = (dto) => firstSegments(dto.name, '.', 2);
const byNamespace: Grouper = (dto) => purlParts.transform(dto.purl)?.namespace;
// no namespace in these ecosystems: the first word of the name (actix-web, actix-codec -> actix)
const byNameWord: Grouper = (dto) => dto.name?.split(/[-_]/)[0] || undefined;

/** Group per PkgType (the value of the Trivy "PkgType" component property). Types not listed are not grouped. */
const groupersByPkgType: Record<string, { grouper: Grouper; addTypeSuffix: boolean }> = {
  // OS packages have no useful name prefix: one big box per OS
  ubuntu: { grouper: () => 'ubuntu', addTypeSuffix: false },
  debian: { grouper: () => 'debian', addTypeSuffix: false },
  alpine: { grouper: () => 'alpine', addTypeSuffix: false },
  azurelinux: { grouper: () => 'azurelinux', addTypeSuffix: false },
  nuget: { grouper: byDottedPrefix, addTypeSuffix: true },
  'dotnet-core': { grouper: byDottedPrefix, addTypeSuffix: true },
  // the module path, e.g. github.com/foo/bar -> github.com/foo, golang.org/x/net -> golang.org/x
  gobinary: { grouper: (dto) => firstSegments(dto.name, '/', 2), addTypeSuffix: true },
  // npm scope (@kbn) from the purl; the name itself has no scope. Unscoped packages have none, so no group
  'node-pkg': { grouper: byNamespace, addTypeSuffix: true },
  // Maven group id from the purl; the name is only the artifact id
  jar: { grouper: byNamespace, addTypeSuffix: true },
  cargo: { grouper: byNameWord, addTypeSuffix: true },
  gemspec: { grouper: byNameWord, addTypeSuffix: true },
  'python-pkg': { grouper: byNameWord, addTypeSuffix: true },
};

/** The graph group of a package, or '' when it has none. */
export function getSbomGroupName(dto: GenericSbomReportDetailDto): string {
  const pkgType = dto.properties?.find((p) => p.name === 'PkgType')?.value;
  const rule = pkgType ? groupersByPkgType[pkgType] : undefined;
  const group = rule?.grouper(dto);
  if (!rule || !group) {
    return '';
  }

  return rule.addTypeSuffix ? `${group} (${pkgType})` : group;
}
