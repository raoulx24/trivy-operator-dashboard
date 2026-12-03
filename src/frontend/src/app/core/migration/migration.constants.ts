import { MigrationStep } from './migration.service';

export const trivyMigrations: readonly MigrationStep[] = [
  { version: '1.4', action: 'deleteAllTableDefinitions' },

  { version: '1.7', action: 'renameTableField', table: 'SBOM Reports - Detailed', oldFieldName: 'repository', newFieldName: 'imageRepository' },
  { version: '1.7', action: 'addTableField', table: 'Watcher States', newFieldName: 'eventsGauge', width: 155 },
  { version: '1.7', action: 'addTableField', table: 'Watcher States', newFieldName: 'recreateAction', width: 185 },

  { version: '2.0', action: 'removeTableExpander', table: 'Config Audit Reports - Details' },
  { version: '2.0', action: 'removeTableExpander', table: 'Infra Assessment Reports - Details' },
  { version: '2.0', action: 'removeTableExpander', table: 'RBAC Assessment Reports - Details' },
  { version: '2.0', action: 'removeTableExpander', table: 'Cluster Infra Assessment Reports - Details' },
  { version: '2.0', action: 'removeTableExpander', table: 'Cluster RBAC Assessment Reports - Details' },

  { version: '2.0', action: 'deleteTableDefinition', table: 'Cluster Compliance Reports - Main' },
  { version: '2.0', action: 'deleteStorageKey', key: 'splitter.Cluster Compliance Reports' },

  { version: '2.0', action: 'deleteTableField', table: 'Config Audit Reports Detailed', oldFieldName: 'messages' },
  { version: '2.0', action: 'deleteTableField', table: 'Infra Assessment Reports Detailed', oldFieldName: 'messages' },
  { version: '2.0', action: 'deleteTableField', table: 'RBAC Assessment Reports Detailed', oldFieldName: 'messages' },
  { version: '2.0', action: 'deleteTableField', table: 'Cluster Infra Assessment Reports Detailed', oldFieldName: 'messages' },
  { version: '2.0', action: 'deleteTableField', table: 'Cluster RBAC Assessment Reports Detailed', oldFieldName: 'messages' },

  { version: '2.0', action: 'renameTableField', table: 'Vulnerability Reports - Main', oldFieldName: 'imageName', newFieldName: 'lastImageNameAndTag' },
  { version: '2.0', action: 'renameTableField', table: 'Exposed Secret Reports - Main', oldFieldName: 'imageName', newFieldName: 'lastImageNameAndTag' },
  { version: '2.0', action: 'renameTableField', table: 'Cluster Vulnerability Reports - Main', oldFieldName: 'imageName', newFieldName: 'imageNameAndTag' },
  { version: '2.0', action: 'renameTableField', table: 'Cluster Vulnerability Reports - Main', oldFieldName: 'imageOsFamily', newFieldName: 'imageOsFamilyAndName' },
  { version: '2.0', action: 'renameTableField', table: 'Vulnerability Reports Detailed', oldFieldName: 'imageRepository', newFieldName: 'imageRegistry' },
  { version: '2.0', action: 'renameTableField', table: 'Cluster Vulnerability Reports Detailed', oldFieldName: 'imageRepository', newFieldName: 'imageRegistry' },
  { version: '2.0', action: 'renameTableField', table: 'Exposed Secret Reports Detailed', oldFieldName: 'imageRepository', newFieldName: 'imageRegistry' },
  { version: '2.0', action: 'renameTableField', table: 'Vulnerability Reports History Detailed', oldFieldName: 'imageRepository', newFieldName: 'imageRegistry' },
  { version: '2.0', action: 'renameTableField', table: 'SBOM Reports - Detailed', oldFieldName: 'imageRepository', newFieldName: 'imageRegistry' },
  { version: '2.0', action: 'renameTableField', table: 'SBOM Reports - Detailed', oldFieldName: 'imageDigest', newFieldName: 'digest' },
  { version: '2.0', action: 'renameTableField', table: 'SBOM Reports - Detailed', oldFieldName: 'hasVulnerabilities', newFieldName: 'hasVulnerabilityReport' },

  { version: '2.0', action: 'renameTableField', table: 'Vulnerability Reports History - Main', oldFieldName: 'isInUse', newFieldName: 'status', dropFilterAndSort: true },
  { version: '2.0', action: 'renameTableField', table: 'Vulnerability Reports History Detailed', oldFieldName: 'isInUse', newFieldName: 'status', dropFilterAndSort: true },
  { version: '2.0', action: 'renameTableField', table: 'Vulnerability Reports - Main', oldFieldName: 'resourceNamespace', newFieldName: '__namespaceNamesSort', dropFilterAndSort: true },
  { version: '2.0', action: 'renameTableField', table: 'Exposed Secret Reports - Main', oldFieldName: 'resourceNamespace', newFieldName: '__namespaceNamesSort', dropFilterAndSort: true },
  { version: '2.0', action: 'renameTableField', table: 'Vulnerability Reports History - Main', oldFieldName: 'resourceNamespace', newFieldName: '__namespaceNamesSort', dropFilterAndSort: true },
  { version: '2.0', action: 'renameTableField', table: 'SBOM Reports - Detailed', oldFieldName: 'resourceNamespace', newFieldName: '__namespaceNamesSort', dropFilterAndSort: true },
  { version: '2.0', action: 'textFiltersStartsWithToContains' },
];
