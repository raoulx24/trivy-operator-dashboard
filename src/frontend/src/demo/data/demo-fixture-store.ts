import { HttpBackend, HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable, shareReplay, switchMap } from 'rxjs';

// written by the sanitizer next to the fixtures
export interface DemoManifest {
  // when the recording ended (ISO); the data is moved as if it had been recorded when the demo loads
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
  'modified', // the vulnerability overview (Trivy's copy of the record)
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
const NO_SHIFT = { ms: 0, days: 0 };
const DAY_MS = 86_400_000;

// how far the recorded dates move: date-times by the time from the recording to the load of the demo (so the recording
// is "now"), dates by the days between the two (UTC). Near midnight an item can land in the next day's bucket
interface DemoDateShift {
  ms: number;
  days: number;
}

// loads the recorded responses (assets/demo/*.json), once each, with their dates moved to today
@Injectable()
export class DemoFixtureStore {
  // straight to the backend (here: the static files), past every interceptor, the demo one included
  private readonly http = new HttpClient(inject(HttpBackend));
  private readonly cache = new Map<string, Observable<unknown>>();

  readonly manifest$: Observable<DemoManifest> = this.http
    .get<DemoManifest>(`${FIXTURES_ROOT}manifest.json`)
    .pipe(shareReplay(1));

  readonly dateShift$: Observable<DemoDateShift> = this.manifest$.pipe(
    map((manifest) => {
      const now = new Date();
      const capturedAt = new Date(manifest.capturedAt);
      return {
        ms: Math.max(0, Math.round((now.getTime() - capturedAt.getTime()) / 1000) * 1000),
        days: Math.max(0, Math.round((this.utcDay(now) - this.utcDay(capturedAt)) / DAY_MS)),
      };
    }),
    shareReplay(1),
  );

  load<T>(name: string, options?: DemoFixtureLoadOptions): Observable<T> {
    const shiftDates = options?.shiftDates ?? true;
    const key = `${name}|${shiftDates}`;
    let fixture$ = this.cache.get(key) as Observable<T> | undefined;
    if (!fixture$) {
      fixture$ = this.dateShift$.pipe(
        switchMap((shift) =>
          this.http
            .get(`${FIXTURES_ROOT}${name}.json`, { responseType: 'text' })
            .pipe(map((text) => this.parse<T>(text, shiftDates ? shift : NO_SHIFT))),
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

  private parse<T>(text: string, shift: DemoDateShift): T {
    if (shift.ms === 0 && shift.days === 0) return JSON.parse(text) as T;

    return JSON.parse(text, (key, value) =>
      typeof value === 'string' && !UNSHIFTED_DATE_KEYS.has(key) ? this.shiftDate(value, shift) : value,
    ) as T;
  }

  // a date by whole days; a date-time by the exact time, written back in UTC (with the fraction only when it had one)
  private shiftDate(value: string, shift: DemoDateShift): string {
    const match = ISO_DATE.exec(value);
    if (!match) return value;

    if (!match[4]) {
      return new Date(Date.UTC(+match[1], +match[2] - 1, +match[3] + shift.days)).toISOString().slice(0, 10);
    }
    // no offset: read as UTC, as the server writes it
    const at = Date.parse(match[8] ? value : `${value}Z`);
    if (Number.isNaN(at)) return value;
    const shifted = new Date(at + shift.ms).toISOString();
    return match[7] ? shifted : `${shifted.slice(0, 19)}Z`;
  }

  private utcDay(date: Date): number {
    return Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate());
  }
}
