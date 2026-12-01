// Contract for everything the app persists on the client side (UI preferences, table state, ...).
// Components depend on this class only, never on a concrete store. Today the store is the browser localStorage
// (LocalStoragePersistenceService); a backend (or a per-user key prefix) can replace it through one provider in
// app.config without touching the consumers.
//
// Values are stored as strings in the exact formats the app has always used, so existing saved data stays readable:
// booleans as 'true'/'false', numbers as their string form, objects as JSON. An implementation only has to provide
// the five primitives (read, write, delete, keysWithPrefix, init); the typed helpers are built on top of them.
export abstract class PersistenceService {
  public static readonly csvFileNameKeyPrefix: string = 'csvFileName.';
  public static readonly trivyTableKeyPrefix: string = 'trivyTable.';

  // --- primitives, implemented by the store ---

  // null when the key is missing or the store is unavailable
  protected abstract read(key: string): string | null;
  // must not throw: persistence is best effort
  protected abstract write(key: string, value: string): void;
  protected abstract delete(key: string): void;

  abstract keysWithPrefix(prefix: string): string[];

  // called once at app startup, before anything reads. A remote store loads its data here so that the reads below
  // can stay synchronous; the browser store has nothing to load.
  async init(): Promise<void> {}

  // --- typed helpers ---

  getString(key: string): string | null {
    return this.read(key);
  }

  setString(key: string, value: string): void {
    this.write(key, value);
  }

  remove(key: string): void {
    this.delete(key);
  }

  getBoolean(key: string): boolean | null {
    return PersistenceService.convertStringToBoolean(this.read(key));
  }

  setBoolean(key: string, value: boolean): void {
    this.write(key, String(value));
  }

  getNumber(key: string): number | null {
    return PersistenceService.convertStringToNumber(this.read(key));
  }

  setNumber(key: string, value: number): void {
    this.write(key, String(value));
  }

  // null for missing, invalid JSON and for valid JSON that is not an object (e.g. "null", "42")
  getObject<T = any>(key: string): T | null {
    const raw = this.read(key);
    return raw === null ? null : PersistenceService.parseObject<T>(raw);
  }

  setObject(key: string, value: unknown): void {
    this.write(key, JSON.stringify(value));
  }

  // --- pure helpers ---

  // returns null for invalid JSON and for valid JSON that is not an object (e.g. "null", "42")
  static parseObject<T = any>(value: string): T | null {
    try {
      const parsed = JSON.parse(value);
      return parsed !== null && typeof parsed === 'object' ? (parsed as T) : null;
    } catch {
      return null;
    }
  }

  static convertStringToBoolean(value: string | null): boolean | null {
    switch (value?.toLowerCase().trim()) {
      case 'true':
      case 'yes':
      case '1':
        return true;
      case 'false':
      case 'no':
      case '0':
        return false;
      default:
        return null;
    }
  }

  static convertStringToNumber(value: string | null): number | null {
    if (value === null) {
      return null;
    }
    const parsedNumber = Number(value);

    return isNaN(parsedNumber) ? null : parsedNumber;
  }

  static toCamelCase(text: string): string {
    return text
      .toLowerCase()
      .replace(/[^a-zA-Z0-9.]+/g, ' ') // keep letters, digits, dot; turn others into spaces
      .trim()
      .split(/\s+/) // split on spaces
      .map((word, index) => (index === 0 ? word : word.charAt(0).toUpperCase() + word.slice(1)))
      .join('');
  }
}
