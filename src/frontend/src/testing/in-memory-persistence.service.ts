import { Injectable } from '@angular/core';

import { PersistenceService } from '@core/persistence/persistence.service';

// a PersistenceService that keeps the values in a map, for the specs:
// { provide: PersistenceService, useClass: InMemoryPersistenceService }
@Injectable()
export class InMemoryPersistenceService extends PersistenceService {
  private readonly values = new Map<string, string>();

  protected read(key: string): string | null {
    return this.values.get(key) ?? null;
  }

  protected write(key: string, value: string): void {
    this.values.set(key, value);
  }

  protected delete(key: string): void {
    this.values.delete(key);
  }

  keysWithPrefix(prefix: string): string[] {
    return [...this.values.keys()].filter((key) => key.startsWith(prefix));
  }
}
