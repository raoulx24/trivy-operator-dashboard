import { HttpBackend, HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable, shareReplay, switchMap } from 'rxjs';

// written by the sanitizer next to the fixtures
export interface DemoManifest {
  // when the data was recorded (ISO); every date is moved by the whole days between that day and today
  capturedAt: string;
}

export interface DemoFixtureLoadOptions {
  // false: the fixture keeps its dates as recorded (e.g. the GitHub releases, which are public facts). Default true.
  shiftDates?: boolean;
}

// dates that are public facts: never moved, wherever they appear
const UNSHIFTED_DATE_KEYS = new Set([
  // the CVE record
  'published',
  'publishedDate',
  'lastModifiedDate',
  // the OS release / end of life / support (endoflife.date)
  'eolFrom',
  'eoasFrom',
  'eoesFrom',
  'osEolFrom',
  'osEoasFrom',
  'ltsFrom',
  'releaseDate',
  'latestDate',
]);

// a date ('2026-12-11') or a date-time ('2026-12-11T14:52:18Z', '2026-12-11T14:52:18.1234567+02:00')
const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})((T\d{2}:\d{2}(:\d{2}(\.\d+)?)?)(Z|[+-]\d{2}:?\d{2})?)?$/;

// a map fixture written in parts (build/demo/sanitize.mjs): '<name>/index' says how many, '<name>/<n>' holds the keys
// of part n
interface DemoShardIndex {
  shards: number;
}

// the part of a key: FNV-1a over the UTF-16 code units, the same as build/demo/demo-config.mjs
export function shardOf(key: string, shards: number): number {
  let hash = 0x811c9dc5;
  for (let i = 0; i < key.length; i++) {
    hash ^= key.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  return hash % shards;
}

const FIXTURES_ROOT = 'assets/demo/';
const DAY_MS = 86_400_000;

// loads the recorded responses (assets/demo/*.json), once each, with their dates moved to today
@Injectable()
export class DemoFixtureStore {
  // straight to the backend (here: the static files), past every interceptor, the demo one included
  private readonly http = new HttpClient(inject(HttpBackend));
  private readonly cache = new Map<string, Observable<unknown>>();

  readonly manifest$: Observable<DemoManifest> = this.http
    .get<DemoManifest>(`${FIXTURES_ROOT}manifest.json`)
    .pipe(shareReplay(1));

  // whole days from the recording day to today (UTC)
  readonly dayShift$: Observable<number> = this.manifest$.pipe(
    map((manifest) => Math.round((this.utcDay(new Date()) - this.utcDay(new Date(manifest.capturedAt))) / DAY_MS)),
    shareReplay(1),
  );

  load<T>(name: string, options?: DemoFixtureLoadOptions): Observable<T> {
    const shiftDates = options?.shiftDates ?? true;
    const key = `${name}|${shiftDates}`;
    let fixture$ = this.cache.get(key) as Observable<T> | undefined;
    if (!fixture$) {
      fixture$ = this.dayShift$.pipe(
        switchMap((dayShift) =>
          this.http
            .get(`${FIXTURES_ROOT}${name}.json`, { responseType: 'text' })
            .pipe(map((text) => this.parse<T>(text, shiftDates ? dayShift : 0))),
        ),
        shareReplay(1),
      );
      this.cache.set(key, fixture$);
    }
    return fixture$;
  }

  // one entry of a map fixture written in parts: only its part is loaded; undefined when the key is not there
  entry<T>(name: string, key: string, options?: DemoFixtureLoadOptions): Observable<T | undefined> {
    return this.load<DemoShardIndex>(`${name}/index`).pipe(
      switchMap((index) => this.load<Record<string, T>>(`${name}/${shardOf(key, index.shards)}`, options)),
      map((part) => (Object.hasOwn(part, key) ? part[key] : undefined)),
    );
  }

  private parse<T>(text: string, dayShift: number): T {
    if (dayShift === 0) return JSON.parse(text) as T;

    return JSON.parse(text, (key, value) =>
      typeof value === 'string' && !UNSHIFTED_DATE_KEYS.has(key) ? this.shiftDate(value, dayShift) : value,
    ) as T;
  }

  // moves the date part only: the time and the offset stay as they are, so the daily buckets keep their items
  private shiftDate(value: string, dayShift: number): string {
    const match = ISO_DATE.exec(value);
    if (!match) return value;

    const date = new Date(Date.UTC(+match[1], +match[2] - 1, +match[3] + dayShift));
    const datePart = date.toISOString().slice(0, 10);
    return `${datePart}${match[4] ?? ''}`;
  }

  private utcDay(date: Date): number {
    return Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate());
  }
}
