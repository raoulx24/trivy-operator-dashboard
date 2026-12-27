import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import {
  vulnerabilityReportsHistoryColumns,
  vulnerabilityReportsHistoryDenormalizedCvesDeltaColumns,
} from '@features/history-reports/vulnerability-reports-history.constants';
import {
  configAuditReportDenormalizedColumns,
  configAuditReportDetailColumns,
} from '@features/trivy-reports/config-audit/config-audit-reports.constants';
import {
  exposedSecretReportColumns,
  exposedSecretReportDenormalizedColumns,
} from '@features/trivy-reports/exposed-secrets/exposed-secret-reports.constants';
import {
  infraAssessmentReportDenormalizedColumns,
  infraAssessmentReportDetailColumns,
} from '@features/trivy-reports/infra-assessment/infra-assessment-reports.constants';
import {
  rbacAssessmentReportDenormalizedColumns,
  rbacAssessmentReportDetailColumns,
} from '@features/trivy-reports/rbac-assessment/rbac-assessment-reports.constants';
import { sbomReportDenormalizedColumns } from '@features/trivy-reports/sbom/sbom-reports.constants';
import {
  clusterVulnerabilityReportColumns,
  clusterVulnerabilityReportDenormalizedColumns,
} from '@features/trivy-reports/vulnerability/cluster-vulnerability-reports.constants';
import {
  vulnerabilityReportColumns,
  vulnerabilityReportDenormalizedColumns,
} from '@features/trivy-reports/vulnerability/vulnerability-reports.constants';
import { namespacedArrayColumns, namespacedColumns } from '@shared/constants/generic.constants';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { LOG_SINKS } from '../logging/log-sink';
import { PersistenceService } from '../persistence/persistence.service';
import { trivyMigrations } from './migration.constants';
import { MigrationService } from './migration.service';

// The tables of 1.9.0 (the last 1.x) whose columns or expander are others in 2.0: the columns as 1.9.0 had them (from its
// sources), and the ones the table has now. A saved order that names a column the table no longer has, or misses one it
// has, hides that column from the user, so after the migration the two lists must hold the same fields.
interface MigratedTable {
  table: string;
  // the fields of 1.9.0, in their order
  saved: string;
  // 1.9.0 had an expander there: a first width without a column
  hadExpander?: boolean;
  hasExpander?: boolean;
  now: readonly TrivyTableColumn[];
}

const counts = 'criticalCount highCount mediumCount lowCount';
const checkDetail = 'severityId category checkId title description remediation';
const cve =
  'resource title severityId installedVersion fixedVersion publishedDate lastModifiedDate score vulnerabilityId';
const sides = (prefix: string) => ['Critical', 'High', 'Medium', 'Low', 'Unknown'].map((x) => prefix + x).join(' ');

const tables: MigratedTable[] = [
  {
    table: 'Vulnerability Reports - Main',
    saved: `resourceNamespace imageName ${counts} unknownCount`,
    hadExpander: true,
    hasExpander: true,
    now: [...namespacedArrayColumns, ...vulnerabilityReportColumns],
  },
  {
    table: 'Vulnerability Reports Detailed',
    saved: `resourceNamespace resourceName resourceKind resourceContainerName imageName imageTag imageDigest imageRepository imageOsFamily imageOsName imageEosl updateTimestamp ${cve}`,
    now: [...namespacedColumns, ...vulnerabilityReportDenormalizedColumns],
  },
  {
    table: 'Cluster Vulnerability Reports - Main',
    saved: `imageName imageOsFamily ${counts} unknownCount`,
    now: clusterVulnerabilityReportColumns,
  },
  {
    table: 'Cluster Vulnerability Reports Detailed',
    saved: `resourceName resourceKind resourceContainerName imageName imageTag imageRepository imageOsFamily imageOsName imageEosl ${cve}`,
    now: clusterVulnerabilityReportDenormalizedColumns,
  },
  {
    table: 'Vulnerability Reports History - Main',
    saved:
      'resourceNamespace imageFull vrsLegend lastCriticalCount lastHighCount lastMediumCount lastLowCount lastUnknownCount isInUse lastChangeMoment deltasCount history deltaLegend criticalAdded highAdded mediumAdded lowAdded unknownAdded',
    now: [...namespacedArrayColumns, ...vulnerabilityReportsHistoryColumns],
  },
  {
    table: 'Vulnerability Reports History Detailed',
    saved: `resourceNamespace imageName imageTag digest imageRepository firstSeenAt lastSeenAt isInUse ${counts} unknownCount ${sides('added')} ${sides('dropped')}`,
    now: [...namespacedColumns, ...vulnerabilityReportsHistoryDenormalizedCvesDeltaColumns],
  },
  {
    table: 'Exposed Secret Reports - Main',
    saved: `resourceNamespace imageName ${counts}`,
    hadExpander: true,
    hasExpander: true,
    now: [...namespacedArrayColumns, ...exposedSecretReportColumns],
  },
  {
    table: 'Exposed Secret Reports Detailed',
    saved:
      'resourceNamespace resourceName resourceKind resourceContainerName imageName imageTag imageRepository severityId category ruleId match target title',
    now: [...namespacedColumns, ...exposedSecretReportDenormalizedColumns],
  },
  {
    table: 'SBOM Reports - Detailed',
    saved: `resourceNamespace imageName imageTag imageDigest imageRepository hasVulnerabilities ${counts} unknownCount`,
    now: [...namespacedArrayColumns, ...sbomReportDenormalizedColumns],
  },
  ...[
    { name: 'Config Audit Reports', now: configAuditReportDetailColumns },
    { name: 'Infra Assessment Reports', now: infraAssessmentReportDetailColumns },
    { name: 'RBAC Assessment Reports', now: rbacAssessmentReportDetailColumns },
    { name: 'Cluster Infra Assessment Reports', now: infraAssessmentReportDetailColumns },
    { name: 'Cluster RBAC Assessment Reports', now: rbacAssessmentReportDetailColumns },
  ].map(({ name, now }): MigratedTable => ({ table: `${name} - Details`, saved: checkDetail, hadExpander: true, now })),
  {
    table: 'Config Audit Reports Detailed',
    saved: `resourceNamespace resourceName resourceKind ${checkDetail} messages`,
    now: [...namespacedColumns, ...configAuditReportDenormalizedColumns],
  },
  {
    table: 'Infra Assessment Reports Detailed',
    saved: `resourceNamespace resourceName resourceKind ${checkDetail} messages`,
    now: [...namespacedColumns, ...infraAssessmentReportDenormalizedColumns],
  },
  {
    table: 'Cluster Infra Assessment Reports Detailed',
    saved: `resourceName resourceKind ${checkDetail} messages`,
    now: infraAssessmentReportDenormalizedColumns,
  },
  {
    table: 'RBAC Assessment Reports Detailed',
    saved: `resourceNamespace resourceName ${checkDetail} messages`,
    now: [...namespacedColumns, ...rbacAssessmentReportDenormalizedColumns],
  },
  {
    table: 'Cluster RBAC Assessment Reports Detailed',
    saved: `resourceName ${checkDetail} messages`,
    now: rbacAssessmentReportDenormalizedColumns,
  },
];

const keyOf = (table: string) => `${PersistenceService.trivyTableKeyPrefix}${table}`;

// what the table saves: each column with its own width (100, 101...), the expander 50, a text filter and a sort on every
// column (more than a user would set, so none is missed)
const savedState = ({ saved, hadExpander }: MigratedTable) => {
  const fields = saved.split(' ');
  return {
    columnOrder: fields,
    columnWidths: [...(hadExpander ? [50] : []), ...fields.map((_, i) => 100 + i)].join(','),
    filters: Object.fromEntries(fields.map((x) => [x, [{ value: 'v', matchMode: 'startsWith', operator: 'and' }]])),
    multiSortMeta: fields.map((field) => ({ field, order: 1 })),
    ...(hadExpander ? { expandedRowKeys: { x: true } } : {}),
  };
};

describe('trivyMigrations', () => {
  let persistence: PersistenceService;
  let service: MigrationService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        { provide: LOG_SINKS, useValue: { write: () => undefined }, multi: true },
      ],
    });
    persistence = TestBed.inject(PersistenceService);
    service = TestBed.inject(MigrationService);
  });

  describe.each(tables)('from 1.9.0: $table', (x) => {
    const migrated = () => {
      persistence.setObject(keyOf(x.table), savedState(x));
      service.applyTableMigrations('1.9.0', '2.0.0', trivyMigrations);
      return persistence.getObject(keyOf(x.table));
    };

    it('has exactly the columns the table has now', () => {
      expect([...migrated().columnOrder].sort()).toEqual(x.now.map((c) => c.field).sort());
    });

    it('has one width per column (and for the expander), each column the one it had', () => {
      const state = migrated();
      const widths = state.columnWidths.split(',').map(Number);

      expect(widths).toHaveLength(state.columnOrder.length + (x.hasExpander ? 1 : 0));
      // only the deleted columns are gone, the others are in the order they were: so are their widths
      const removed = x.saved.split(' ').indexOf('messages');
      const kept = x.saved
        .split(' ')
        .map((_, i) => 100 + i)
        .filter((_, i) => i !== removed);
      expect(widths).toEqual([...(x.hasExpander ? [50] : []), ...kept]);
    });

    it('filters and sorts only by columns it has, and no filter is "starts with"', () => {
      const state = migrated();
      const fields = x.now.map((c) => c.field);

      expect(fields).toEqual(expect.arrayContaining(Object.keys(state.filters)));
      expect(fields).toEqual(expect.arrayContaining(state.multiSortMeta.map((m: { field: string }) => m.field)));
      expect(JSON.stringify(state.filters)).not.toContain('startsWith');
    });

    it('stays the same when it is applied again', () => {
      const once = migrated();
      service.applyTableMigrations('1.9.0', '2.0.0', trivyMigrations);

      expect(persistence.getObject(keyOf(x.table))).toEqual(once);
    });
  });

  it('forgets the main table and the splitter of the compliance page, remade in 2.0', () => {
    persistence.setObject(keyOf('Cluster Compliance Reports - Main'), { columnOrder: ['name'] });
    persistence.setString('splitter.Cluster Compliance Reports', '[50,50]');

    service.applyTableMigrations('1.9.0', '2.0.0', trivyMigrations);

    expect(persistence.keysWithPrefix('')).toEqual([]);
  });

  it('starts over the tables saved before 1.4, and keeps the other settings', () => {
    persistence.setObject(keyOf('Watcher States'), { columnOrder: ['status'], columnWidths: '10' });
    persistence.setString('mainSettings.isDarkMode', 'true');

    service.applyTableMigrations('1.0', '2.0.0', trivyMigrations);

    expect(persistence.keysWithPrefix('')).toEqual(['mainSettings.isDarkMode']);
  });

  it('adds the columns 1.7 brought to the watcher states', () => {
    persistence.setObject(keyOf('Watcher States'), { columnOrder: ['status', 'lastException'], columnWidths: '10,20' });

    service.applyTableMigrations('1.6', '2.0.0', trivyMigrations);

    expect(persistence.getObject(keyOf('Watcher States'))).toEqual({
      columnOrder: ['status', 'lastException', 'eventsGauge', 'recreateAction'],
      columnWidths: '10,20,155,185',
    });
  });

  // before 1.7 the registry column had yet another name: both renames are applied
  it('follows the registry column of the SBOM details from 1.6', () => {
    const table = keyOf('SBOM Reports - Detailed');
    persistence.setObject(table, { columnOrder: ['imageName', 'repository'], columnWidths: '10,20' });

    service.applyTableMigrations('1.6', '2.0.0', trivyMigrations);

    expect(persistence.getObject(table)).toEqual({
      columnOrder: ['imageName', 'imageRegistry'],
      columnWidths: '10,20',
    });
  });

  it('changes nothing once 2.0 ran', () => {
    const state = savedState(tables[0]);
    persistence.setObject(keyOf(tables[0].table), state);

    service.applyTableMigrations('2.0.0', '2.0.1', trivyMigrations);

    expect(persistence.getObject(keyOf(tables[0].table))).toEqual(state);
  });
});
