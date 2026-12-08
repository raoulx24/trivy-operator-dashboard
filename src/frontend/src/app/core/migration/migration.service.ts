import { inject, Injectable } from '@angular/core';
import { VersionUtils } from '@shared/utils/version.utils';
import { injectLogger } from '../logging/inject-logger';
import { PersistenceService } from '../persistence/persistence.service';

export type MigrationAction =
  | 'deleteAllTableDefinitions'
  | 'deleteTableDefinition'
  | 'deleteStorageKey'
  | 'deleteTableField'
  | 'addTableField'
  | 'renameTableField'
  | 'removeTableExpander'
  | 'textFiltersStartsWithToContains';

export interface MigrationStep {
  version: string;
  action: MigrationAction;
  table?: string;
  oldFieldName?: string;
  newFieldName?: string;
  width?: number;
  anchorLeft?: string;
  anchorRight?: string;
  // deleteStorageKey: the raw storage key (not a table name)
  key?: string;
  // renameTableField: the values of the field changed meaning, so its saved filter and sort are dropped, not carried over
  dropFilterAndSort?: boolean;
}

@Injectable({
  providedIn: 'root',
})
export class MigrationService {
  private readonly log = injectLogger('Migration');
  private readonly persistence = inject(PersistenceService);

  applyTableMigrations(fromVersion: string, toVersion: string, migrationSteps: readonly MigrationStep[]) {
    for (const step of migrationSteps) {
      if (!this.isFirstVersionOlder(fromVersion, step.version) || this.isFirstVersionOlder(toVersion, step.version))
        continue;
      this.log.debug(`Applying migration step: ${step.action}`, { data: { version: step.version } });

      switch (step.action) {
        case 'deleteAllTableDefinitions': {
          const keys = this.persistence.keysWithPrefix(PersistenceService.trivyTableKeyPrefix);
          for (const key of keys) {
            this.persistence.remove(key);
          }
          break;
        }
        case 'deleteTableDefinition': {
          if (!step.table) break;
          const key = this.getTableKey(step.table);
          if (key) this.persistence.remove(key);
          break;
        }
        case 'deleteStorageKey': {
          if (step.key) this.persistence.remove(step.key);
          break;
        }
        case 'deleteTableField': {
          if (!step.table || !step.oldFieldName) break;
          const key = this.getTableKey(step.table);
          const state = this.getTableDefinition(key);
          if (!state || !state.columnOrder) break;

          const indexToRemove = state.columnOrder.indexOf(step.oldFieldName);
          if (indexToRemove === -1) break;

          const offset = this.expanderOffset(state);
          state.columnOrder.splice(indexToRemove, 1);

          const widths = state.columnWidths?.split(',') ?? [];
          widths.splice(indexToRemove + offset, 1);
          state.columnWidths = widths.join(',');
          this.dropFieldFilterAndSort(state, step.oldFieldName);

          this.persistence.setObject(key, state);
          break;
        }
        case 'addTableField': {
          if (!step.table || !step.newFieldName) break;
          const key = this.getTableKey(step.table);
          const state = this.getTableDefinition(key);
          if (!state || !state.columnOrder || state.columnOrder.includes(step.newFieldName)) break;

          let insertAt = state.columnOrder.length; // default to end

          if (step.anchorLeft && state.columnOrder.includes(step.anchorLeft)) {
            insertAt = state.columnOrder.indexOf(step.anchorLeft) + 1;
          } else if (step.anchorRight && state.columnOrder.includes(step.anchorRight)) {
            insertAt = state.columnOrder.indexOf(step.anchorRight);
          }

          const offset = this.expanderOffset(state);
          state.columnOrder.splice(insertAt, 0, step.newFieldName);
          state.columnWidths = this.insertWidth(state.columnWidths, insertAt + offset, step.width ?? 100);

          this.persistence.setObject(key, state);
          break;
        }
        case 'renameTableField': {
          if (!step.table || !step.oldFieldName || !step.newFieldName) break;
          const key = this.getTableKey(step.table);
          const state = this.getTableDefinition(key);
          if (!state || !state.columnOrder) break;
          if (state.columnOrder.includes(step.newFieldName)) break;

          const renameIndex = state.columnOrder.indexOf(step.oldFieldName);
          if (renameIndex !== -1) {
            state.columnOrder[renameIndex] = step.newFieldName;
            if (step.dropFilterAndSort) {
              this.dropFieldFilterAndSort(state, step.oldFieldName);
            } else {
              this.renameFieldFilterAndSort(state, step.oldFieldName, step.newFieldName);
            }
            this.persistence.setObject(key, state);
          }
          break;
        }
        case 'removeTableExpander': {
          if (!step.table) break;
          const key = this.getTableKey(step.table);
          const state = this.getTableDefinition(key);
          if (!state) break;

          if (this.expanderOffset(state) === 1) {
            state.columnWidths = state.columnWidths.split(',').slice(1).join(',');
          }
          delete state.expandedRowKeys;
          this.persistence.setObject(key, state);
          break;
        }
        case 'textFiltersStartsWithToContains': {
          // the text column filters now default to "contains"; the saved filters of every table keep their old mode
          for (const key of this.persistence.keysWithPrefix(PersistenceService.trivyTableKeyPrefix)) {
            const state = this.getTableDefinition(key);
            if (!state?.filters) continue;

            let changed = false;
            for (const field of Object.keys(state.filters)) {
              const constraints = state.filters[field];
              for (const constraint of Array.isArray(constraints) ? constraints : [constraints]) {
                if (constraint?.matchMode === 'startsWith') {
                  constraint.matchMode = 'contains';
                  changed = true;
                }
              }
            }
            if (changed) this.persistence.setObject(key, state);
          }
          break;
        }
        default:
          this.log.warn(`Unknown migration action: ${step.action}`, { toast: false });
      }
    }
  }

  // the expander column has no field, so it is in columnWidths (one width per header cell) but not in columnOrder
  private expanderOffset(state: any): number {
    const widths =
      typeof state.columnWidths === 'string' && state.columnWidths !== '' ? state.columnWidths.split(',') : [];
    return state.columnOrder && widths.length === state.columnOrder.length + 1 ? 1 : 0;
  }

  private dropFieldFilterAndSort(state: any, field: string) {
    if (state.filters) delete state.filters[field];
    if (state.sortField === field) {
      delete state.sortField;
      delete state.sortOrder;
    }
    if (Array.isArray(state.multiSortMeta)) {
      state.multiSortMeta = state.multiSortMeta.filter((x: any) => x?.field !== field);
    }
  }

  private renameFieldFilterAndSort(state: any, oldField: string, newField: string) {
    if (state.filters && oldField in state.filters) {
      state.filters[newField] = state.filters[oldField];
      delete state.filters[oldField];
    }
    if (state.sortField === oldField) state.sortField = newField;
    if (Array.isArray(state.multiSortMeta)) {
      for (const meta of state.multiSortMeta) if (meta?.field === oldField) meta.field = newField;
    }
  }

  private isFirstVersionOlder(firstVersion: string, secondVersion: string): boolean {
    return VersionUtils.parseVersion(firstVersion) < VersionUtils.parseVersion(secondVersion);
  }

  private getTableKey(tableName: string): string {
    return `${PersistenceService.trivyTableKeyPrefix}${tableName}`;
  }

  private getTableDefinition(key: string): any {
    return this.persistence.getObject(key);
  }

  private insertWidth(existing: string = '', index: number, width: number): string {
    const arr = existing.split(',');
    arr.splice(index, 0, String(width));
    return arr.join(',');
  }
}
