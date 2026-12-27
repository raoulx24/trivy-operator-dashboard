import { signal, Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { BackendSettingsDto } from '@api/models/backend-settings-dto';
import { CveInfoDto } from '@api/models/cve-info-dto';
import { ImageUpdateInfoDto } from '@api/models/image-update-info-dto';
import { CveEnrichmentService } from '@api/services/cve-enrichment.service';
import { ImageUpdatesService } from '@api/services/image-updates.service';
import { FakeHubConnectionFactory } from '../../../testing/fake-hub-connection';
import { RecordingLogSink } from '../../../testing/recording-log-sink';
import { LOG_SINKS } from '../logging/log-sink';
import { MainAppInitService } from '../services/main-app-init.service';
import { ScanOnDemandHubService } from '../services/scan-on-demand-hub.service';
import { SessionRedirectService } from '../services/session-redirect.service';
import { HubConnectionFactory } from '../signalr/hub-connection-factory';
import { CveEnrichmentStateService } from './cve-enrichment-state.service';
import { ImageUpdatesStateService } from './image-updates-state.service';

let requests: Subject<never>[];
let sink: RecordingLogSink;
let hubs: FakeHubConnectionFactory;
const redirectToLogin = vi.fn();
const request = () => {
  requests.push(new Subject());
  return requests.at(-1);
};
const answer = (index: number, value: unknown) => requests[index].next(value as never);

const create = <T>(type: Type<T>, settings: Partial<BackendSettingsDto>): T => {
  TestBed.configureTestingModule({
    providers: [
      { provide: MainAppInitService, useValue: { backendSettingsDto: signal(settings) } },
      { provide: CveEnrichmentService, useValue: { getCveEnrichments: request } },
      { provide: ImageUpdatesService, useValue: { getImageUpdates: request } },
      { provide: LOG_SINKS, useValue: sink, multi: true },
      { provide: HubConnectionFactory, useValue: hubs },
      { provide: SessionRedirectService, useValue: { redirectToLogin } },
    ],
  });
  return TestBed.inject(type);
};

beforeEach(() => {
  requests = [];
  sink = new RecordingLogSink();
  hubs = new FakeHubConnectionFactory();
  redirectToLogin.mockClear();
});

// what the two services have in common
describe.each([
  ['CveEnrichmentStateService', CveEnrichmentStateService, 'isCveEnrichmentEnabled'],
  ['ImageUpdatesStateService', ImageUpdatesStateService, 'isImageUpdatesEnabled'],
] as [string, Type<CveEnrichmentStateService | ImageUpdatesStateService>, string][])('%s', (_, type, setting) => {
  it('asks once, however many need it, and again when told to load', () => {
    const service = create(type, { [setting]: true });
    service.ensureLoaded();
    service.ensureLoaded();
    expect(requests).toHaveLength(1);

    service.load();
    service.ensureLoaded();
    expect(requests).toHaveLength(2);
    // the older request is given up
    expect(requests.map((x) => x.observed)).toEqual([false, true]);
  });

  it('asks nothing while the feature is off', () => {
    const service = create(type, { [setting]: false });
    service.ensureLoaded();
    service.load();

    expect(requests).toHaveLength(0);
  });

  it('logs an error', () => {
    create(type, { [setting]: true }).load();
    requests[0].error(new Error('down'));

    expect(sink.entries.map((x) => x.error?.message)).toEqual(['down']);
  });
});

describe('CveEnrichmentStateService', () => {
  it('finds a CVE by its upper case id, and keeps the ones it has when a load fails, without a toast', () => {
    const service = create(CveEnrichmentStateService, { isCveEnrichmentEnabled: true });
    service.load();
    answer(0, [{ cveId: 'cve-2026-1' } as CveInfoDto]);
    const loaded = service.byId();
    expect([...loaded.keys()]).toEqual(['CVE-2026-1']);

    service.load();
    requests[1].error(new Error('down'));
    expect(service.byId()).toBe(loaded);
    expect(sink.entries[0]).toMatchObject({ level: 'warn', toast: false });
  });
});

describe('ImageUpdatesStateService', () => {
  const image = (digest: string, newerPatch?: string) =>
    ({ digest, newerPatch, tagState: 1, newerTagState: 2 }) as ImageUpdateInfoDto;
  let service: ImageUpdatesStateService;

  beforeEach(() => (service = create(ImageUpdatesStateService, { isImageUpdatesEnabled: true })));

  it('is loading only while it has nothing to show', () => {
    expect(service.isLoading()).toBe(false);
    service.load();
    expect(service.isLoading()).toBe(true);
    answer(0, [image('a')]);
    expect(service.isLoading()).toBe(false);

    service.load();
    expect(service.isLoading()).toBe(false);
  });

  it('is not loading any more after an error', () => {
    service.load();
    requests[0].error(new Error('down'));

    expect(service.isLoading()).toBe(false);
  });

  it('gives the update of an image only when it has one', () => {
    service.load();
    answer(0, [image('a', '1.2.4'), image('b')]);

    expect(service.updateOf('a')?.newerPatch).toBe('1.2.4');
    expect(['b', 'c', null, undefined].map((x) => service.updateOf(x))).toEqual(Array(4).fill(undefined));
    expect([...service.byDigest().keys()]).toEqual(['a', 'b']);
  });
});

describe('ScanOnDemandHubService', () => {
  it('does not connect while scan on demand is off', () => {
    const service = create(ScanOnDemandHubService, { isScanOnDemandEnabled: false });

    expect(hubs.created).toHaveLength(0);
    expect(service.isConnected()).toBe(false);
  });

  it('counts a change on each message, and on each (re)connect as it may have missed some', () => {
    const service = create(ScanOnDemandHubService, { isScanOnDemandEnabled: true });
    const [hub] = hubs.created;
    expect([hub.isStarted, service.changes(), service.isConnected()]).toEqual([true, 0, false]);

    hub.connect();
    expect([service.changes(), service.isConnected()]).toEqual([1, true]);
    hub.receive('ScansChanged');
    expect(service.changes()).toBe(2);
    hub.drop();
    expect([service.changes(), service.isConnected()]).toEqual([2, false]);
    hub.connect();
    expect(service.changes()).toBe(3);
  });

  it('stays quiet about the connection, and goes to the login page when signed out', () => {
    create(ScanOnDemandHubService, { isScanOnDemandEnabled: true });
    const { options } = hubs.created[0];
    options.onUnauthorized?.();

    expect(options.url).toMatch(/scan-on-demand-hub$/);
    expect(options.isQuiet).toBe(true);
    expect(redirectToLogin).toHaveBeenCalledOnce();
  });
});
