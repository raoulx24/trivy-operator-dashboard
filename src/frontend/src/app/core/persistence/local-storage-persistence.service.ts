import { Injectable } from '@angular/core';
import { PersistenceService } from './persistence.service';

// Browser localStorage store. Every call is guarded: localStorage can throw (privacy modes, quota), and persisting
// is best effort.
@Injectable()
export class LocalStoragePersistenceService extends PersistenceService {
  protected read(key: string): string | null {
    try {
      return localStorage.getItem(key);
    } catch {
      return null;
    }
  }

  protected write(key: string, value: string): void {
    try {
      localStorage.setItem(key, value);
    } catch {}
  }

  protected delete(key: string): void {
    try {
      localStorage.removeItem(key);
    } catch {}
  }

  keysWithPrefix(prefix: string): string[] {
    const keys: string[] = [];
    try {
      for (let i = 0; i < localStorage.length; i++) {
        const key = localStorage.key(i);
        if (key && key.startsWith(prefix)) {
          keys.push(key);
        }
      }
    } catch {}
    return keys;
  }
}
