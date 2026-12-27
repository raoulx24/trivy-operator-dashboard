import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AlertDto } from '@api/models/alert-dto';
import { FakeHubConnection, FakeHubConnectionFactory } from '../../../testing/fake-hub-connection';
import { LOG_SINKS } from '../logging/log-sink';
import { HubConnectionFactory } from '../signalr/hub-connection-factory';
import { AlertsService } from './alerts.service';
import { SessionRedirectService } from './session-redirect.service';

const alertOf = (emitter: string, emitterKey: string[]): AlertDto => ({
  category: 'Watcher',
  emitter,
  emitterKey,
  message: `${emitter} ${emitterKey.join('/')}`,
  severity: 'Error',
});

describe('AlertsService', () => {
  let service: AlertsService;
  let hub: FakeHubConnection;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: HubConnectionFactory, useClass: FakeHubConnectionFactory },
        { provide: LOG_SINKS, useValue: { write: () => undefined }, multi: true },
      ],
    });
    service = TestBed.inject(AlertsService);
    hub = (TestBed.inject(HubConnectionFactory) as FakeHubConnectionFactory).created[0];
  });

  it('starts its hub connection', () => {
    expect(hub.isStarted).toBe(true);
    expect(hub.options.url).toMatch(/alerts-hub$/);
  });

  it('adds the alerts it receives', () => {
    const alert = alertOf('Watcher', ['ctx', 'ns1']);
    hub.receive('ReceiveAddedAlert', alert);

    expect(service.alerts()).toEqual([alert]);
  });

  it('removes only the alert with the same emitter and key', () => {
    const removed = alertOf('Watcher', ['ctx', 'ns1']);
    const kept = [
      alertOf('Watcher', ['ctx', 'ns2']),
      alertOf('Watcher', ['ctx']),
      alertOf('Watcher', ['ctx', 'ns1', 'x']),
      alertOf('Other', ['ctx', 'ns1']),
    ];
    [removed, ...kept].forEach((alert) => hub.receive('ReceiveAddedAlert', alert));

    hub.receive('ReceiveRemovedAlert', removed);

    expect(service.alerts()).toEqual(kept);
  });

  it('clears the alerts when the connection drops: the hub sends them again', () => {
    hub.receive('ReceiveAddedAlert', alertOf('Watcher', ['ctx', 'ns1']));

    hub.drop();

    expect(service.alerts()).toEqual([]);
  });

  it('takes the alerts sent again after a reconnect as the current ones', () => {
    hub.receive('ReceiveAddedAlert', alertOf('Watcher', ['ctx', 'gone']));
    hub.drop();
    hub.connect();
    hub.receive('ReceiveAddedAlert', alertOf('Watcher', ['ctx', 'still there']));

    expect(service.alerts().map((x) => x.emitterKey[1])).toEqual(['still there']);
  });

  it('ignores the removal of an alert it does not have', () => {
    const alert = alertOf('Watcher', ['ctx', 'ns1']);
    hub.receive('ReceiveAddedAlert', alert);
    hub.receive('ReceiveRemovedAlert', alertOf('Watcher', ['ctx', 'other']));

    expect(service.alerts()).toEqual([alert]);
  });

  // raised while the page connects: in the list the hub sends on connect, and as a new one
  it('shows once, in its place, an alert it receives twice: the last one', () => {
    const alert = alertOf('Watcher', ['ctx', 'ns1']);
    const other = alertOf('Watcher', ['ctx', 'ns2']);
    [alert, other, { ...alert, message: 'new' }].forEach((x) => hub.receive('ReceiveAddedAlert', x));

    expect(service.alerts()).toEqual([{ ...alert, message: 'new' }, other]);
  });

  it('signs in again when the hub says the session is gone', () => {
    const redirect = vi.spyOn(TestBed.inject(SessionRedirectService), 'redirectToLogin').mockReturnValue();
    hub.options.onUnauthorized?.();

    expect(redirect).toHaveBeenCalledOnce();
  });

  it('removes the fake alerts of the dev console, never the real ones', () => {
    const alert = alertOf('Watcher', ['ctx', 'ns1']);
    hub.receive('ReceiveAddedAlert', alert);
    service.addFakeAlerts(2);
    service.addFakeAlerts(1);
    expect(
      service
        .alerts()
        .slice(1)
        .map((x) => x.emitterKey[0]),
    ).toEqual(['fake-1', 'fake-2', 'fake-3']);

    service.clearFakeAlerts();
    expect(service.alerts()).toEqual([alert]);
  });
});
