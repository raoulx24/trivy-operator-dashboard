import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { RecordingLogSink } from '../../../testing/recording-log-sink';
import { LOG_SINKS, LogSink } from './log-sink';
import { LogEntry } from './log.models';
import { LogService } from './log.service';
import { normalizeError } from './normalize-error';
import { MemorySink } from './sinks/memory.sink';

describe('LogService', () => {
  const failing: LogSink = {
    write: () => {
      throw new Error('full');
    },
  };
  let sink: RecordingLogSink;
  let log: LogService;

  beforeEach(() => {
    vi.useFakeTimers();
    sink = new RecordingLogSink();
    TestBed.configureTestingModule({ providers: [{ provide: LOG_SINKS, useValue: sink, multi: true }] });
    log = TestBed.inject(LogService);
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  const messages = () => sink.entries.map((x) => `${x.level} ${x.message}${x.suppressed ? ` +${x.suppressed}` : ''}`);

  it('sends the entry to its sinks, with the time and the error in one shape', () => {
    vi.setSystemTime(1000);
    log.warn('failed', { source: 'Page', code: 'c1', error: 'boom', data: { a: 1 }, toast: false });

    expect(sink.entries).toEqual([
      {
        level: 'warn',
        message: 'failed',
        source: 'Page',
        timestamp: 1000,
        code: 'c1',
        error: { name: 'Error', message: 'boom' },
        data: { a: 1 },
        toast: false,
      },
    ]);
  });

  it('drops the repeats of a warning or an error within 5 s, and counts them on the next one', () => {
    log.error('down', { source: 'Hub' });
    vi.advanceTimersByTime(3000);
    log.error('down', { source: 'Hub' });
    log.error('down', { source: 'Hub' });
    expect(messages()).toEqual(['error down']);

    // just before the sweep would report them
    vi.advanceTimersByTime(1999);
    vi.setSystemTime(Date.now() + 1);
    log.error('down', { source: 'Hub' });
    expect(messages()).toEqual(['error down', 'error down +2']);
  });

  it('drops only what is the same: level, source and message', () => {
    log.error('down', { source: 'Hub' });
    log.warn('down', { source: 'Hub' });
    log.error('down', { source: 'Alerts' });
    log.error('up', { source: 'Hub' });

    expect(sink.entries).toHaveLength(4);
  });

  it('never drops debug and info', () => {
    log.debug('a', { source: 'x' });
    log.debug('a', { source: 'x' });
    log.info('b', { source: 'x' });
    log.info('b', { source: 'x' });

    expect(messages()).toEqual(['debug a', 'debug a', 'info b', 'info b']);
  });

  it('reports the dropped ones once it is quiet, without a toast and with the data of the last', () => {
    log.error('down', { source: 'Hub', data: 1, toast: true });
    log.error('down', { source: 'Hub', data: 2, toast: true });
    vi.advanceTimersByTime(5000);

    expect(messages()).toEqual(['error down', 'error down +1']);
    expect(sink.entries[1]).toMatchObject({ data: 2, toast: false });

    // reported once, and nothing is left running
    vi.advanceTimersByTime(60_000);
    expect(sink.entries).toHaveLength(2);
    expect(vi.getTimerCount()).toBe(0);
  });

  it('says nothing more of an entry that had no repeats', () => {
    log.error('down', { source: 'Hub' });
    vi.advanceTimersByTime(60_000);

    expect(messages()).toEqual(['error down']);
  });

  it('stops its timer with the app', () => {
    log.error('down', { source: 'Hub' });
    expect(vi.getTimerCount()).toBe(1);
    TestBed.resetTestingModule();

    expect(vi.getTimerCount()).toBe(0);
  });

  it('goes on when a sink fails', () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [failing, sink].map((useValue) => ({ provide: LOG_SINKS, useValue, multi: true })),
    });
    TestBed.inject(LogService).info('hello', { source: 'x' });

    expect(messages()).toEqual(['info hello']);
    expect(consoleError).toHaveBeenCalledOnce();
  });

  it('gives a logger with its own source, read at each call, that a call can replace', () => {
    let title = 'Home';
    const logger = log.for(() => title);
    logger.info('a');
    title = 'SBOM';
    logger.debug('b');
    logger.warn('c', { source: 'Table', code: 'c1' });
    log.for('Fixed').error('d');

    expect(sink.entries.map((x) => `${x.source} ${x.level} ${x.message}`)).toEqual([
      'Home info a',
      'SBOM debug b',
      'Table warn c',
      'Fixed error d',
    ]);
    expect(sink.entries[2].code).toBe('c1');
  });
});

describe('normalizeError', () => {
  it('keeps the status of an HTTP error, and the stack of the others', () => {
    const http = new HttpErrorResponse({ status: 503, statusText: 'Down', url: '/api/x' });
    const error = new TypeError('no');

    expect(normalizeError(http)).toEqual({ name: 'HttpErrorResponse', message: http.message, status: 503 });
    expect(normalizeError(error)).toEqual({ name: 'TypeError', message: 'no', stack: error.stack });
  });

  it('writes anything else as a message', () => {
    const circular: { self?: unknown } = {};
    circular.self = circular;

    expect(normalizeError('boom')).toEqual({ name: 'Error', message: 'boom' });
    expect(normalizeError({ code: 7 })).toEqual({ name: 'Error', message: '{"code":7}' });
    expect(normalizeError(circular)).toEqual({ name: 'Error', message: '[object Object]' });
    expect(normalizeError(0)).toEqual({ name: 'Error', message: '0' });
    expect([normalizeError(null), normalizeError(undefined)]).toEqual([undefined, undefined]);
  });
});

describe('MemorySink', () => {
  const entry = (message: string): LogEntry => ({ level: 'info', message, source: 'x', timestamp: 0 });

  it('keeps the last 500 entries', () => {
    const sink = new MemorySink();
    for (let i = 1; i <= 501; i++) sink.write(entry(`${i}`));

    expect(sink.entries()).toHaveLength(500);
    expect(sink.entries()[0].message).toBe('2');
    expect(sink.lastEntry()?.message).toBe('501');
  });

  it('never gives an id twice, not even once cleared, and leaves the entry it receives as it is', () => {
    const sink = new MemorySink();
    const first = entry('a');
    sink.write(first);
    sink.clear();
    expect([sink.entries(), sink.lastEntry()]).toEqual([[], null]);

    sink.write(entry('b'));
    expect(sink.entries().map((x) => x.id)).toEqual([2]);
    expect(first).toEqual(entry('a'));
  });
});
