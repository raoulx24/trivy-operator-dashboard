import { Directive, inject } from '@angular/core';
import { PersistenceService } from '@core/persistence/persistence.service';
import { Table } from '@openng/optimus-ui/table';

// Optimus can only keep table state in window.localStorage/sessionStorage ('stateStorage' has no custom option).
// This directive swaps the storage the p-table uses for one backed by PersistenceService, so table state goes
// through the same abstraction as everything else.
//
// It replaces Table.getStorage() on the instance. That method is public but not a documented extension point:
// checked against Optimus UI 1.0.2 (a port of PrimeNG 21), where every storage access (saveState, restoreState, clearState,
// restoreColumnOrder) goes through this.getStorage(), so 'stateStorage' is then unused. Check this again on Optimus
// upgrades.
//
// Timing: the table first reads storage on its first input changes (ngOnChanges: 'value' restores the state,
// 'columns' the column order). A directive constructor runs before that, right after the host's.
@Directive({ selector: 'p-table[todPersistedState]' })
export class PersistedTableStateDirective {
  private readonly persistence = inject(PersistenceService);

  constructor() {
    const table = inject(Table);
    const storage = {
      getItem: (key: string) => this.persistence.getString(key),
      setItem: (key: string, value: string) => this.persistence.setString(key, value),
      removeItem: (key: string) => this.persistence.remove(key),
    };
    table.getStorage = () => storage as unknown as Storage;
  }
}
