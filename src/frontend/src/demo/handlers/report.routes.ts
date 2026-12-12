import { map } from 'rxjs';

import { DemoReportFilter, digestFileName, inNamespace } from '../data/demo-report-filter';
import { DemoRoute, fixtureNameOf, fixtureRoute } from '../http/demo-route';

type Row = { resourceNamespace?: string | null };
type ImageReport = { digest?: string | null };

// a list the page filters with its toolbar (namespaces, severities)
function filteredRoute(path: string, kind: 'image' | 'resource'): DemoRoute {
  const name = fixtureNameOf(path);
  return {
    method: 'GET',
    path,
    handle: (request, context) =>
      context.fixtures.load<object[]>(name).pipe(
        map((reports) => {
          const filter = DemoReportFilter.fromQuery(request.query);
          return kind === 'image' ? filter.imageReports(reports) : filter.resourceReports(reports);
        }),
      ),
  };
}

// a denormalized list, for one namespace when the page asks for one
function denormalizedRoute(path: string): DemoRoute {
  const name = fixtureNameOf(path);
  return {
    method: 'GET',
    path,
    handle: (request, context) =>
      context.fixtures.load<Row[]>(name).pipe(map((rows) => inNamespace(rows, request.query))),
  };
}

// one image of a grouped-by-image list, by its digest (taken from the whole list; 404 when it is not there)
function imageByDigestRoute(path: string, listPath: string): DemoRoute {
  const name = fixtureNameOf(listPath);
  return {
    method: 'GET',
    path,
    handle: (request, context) =>
      context.fixtures
        .load<ImageReport[]>(name)
        .pipe(map((images) => images.find((image) => image.digest === request.pathParams['digest']) ?? null)),
  };
}

// the report pages: each list as the toolbar filters it, its denormalized rows (the detailed page), its namespaces
export const reportRoutes: DemoRoute[] = [
  // cluster reports (no namespaces; severities only)
  fixtureRoute('api/cluster-compliance-reports'),
  fixtureRoute('api/cluster-compliance-reports/denormalized'),
  filteredRoute('api/cluster-config-audit-reports', 'resource'),
  fixtureRoute('api/cluster-config-audit-reports/denormalized'),
  filteredRoute('api/cluster-infra-assessment-reports', 'resource'),
  fixtureRoute('api/cluster-infra-assessment-reports/denormalized'),
  filteredRoute('api/cluster-rbac-assessment-reports', 'resource'),
  fixtureRoute('api/cluster-rbac-assessment-reports/denormalized'),
  filteredRoute('api/cluster-vulnerability-reports', 'resource'),
  fixtureRoute('api/cluster-vulnerability-reports/denormalized'),
  fixtureRoute('api/cluster-sbom-reports'),
  fixtureRoute('api/cluster-sbom-reports/minimal'),

  // one report per resource
  ...['config-audit-reports', 'infra-assessment-reports', 'rbac-assessment-reports'].flatMap((type) => [
    filteredRoute(`api/${type}`, 'resource'),
    denormalizedRoute(`api/${type}/denormalized`),
    fixtureRoute(`api/${type}/active-namespaces`),
  ]),

  // grouped by image
  ...['exposed-secret-reports', 'vulnerability-reports'].flatMap((type) => [
    filteredRoute(`api/${type}/grouped-by-image`, 'image'),
    fixtureRoute(`api/${type}/grouped-by-image/minimal`),
    imageByDigestRoute(`api/${type}/grouped-by-image/{digest}`, `api/${type}/grouped-by-image`),
    denormalizedRoute(`api/${type}/denormalized`),
    fixtureRoute(`api/${type}/active-namespaces`),
  ]),

  // SBOMs: one fixture per image (they are large: only the opened one is loaded)
  fixtureRoute('api/sbom-reports/grouped-by-image/minimal'),
  fixtureRoute('api/sbom-reports/active-namespaces'),
  {
    method: 'GET',
    path: 'api/sbom-reports/grouped-by-image/{digest}',
    handle: (request, context) =>
      context.fixtures.load(`sbom-reports_grouped-by-image/${digestFileName(request.pathParams['digest'])}`),
  },
];
