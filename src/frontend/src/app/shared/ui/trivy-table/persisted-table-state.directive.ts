import { Directive, inject } from '@angular/core';
import { Table } from 'primeng/table';
import { PersistenceService } from '@core/persistence/persistence.service';

// PrimeNG can only keep table state in window.localStorage/sessionStorage ('stateStorage' has no custom option).
// This directive swaps the storage the p-table uses for one backed by PersistenceService, so table state goes
// through the same abstraction as everything else. A directive constructor runs right after the host component's
// constructor and before its ngOnInit, which is where the table first reads its state.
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
