import { inject, Injectable, isDevMode, signal } from '@angular/core';

import { ApiConfiguration } from '@api/api-configuration';
import { AlertDto } from '@api/models/alert-dto';
import { RetryPolicy } from '@shared/utils/retry-policy.utils';
import { injectLogger } from '../logging/inject-logger';
import { HubConnectionFactory } from '../signalr/hub-connection-factory';
import { HubConnectionLike } from '../signalr/hub-connection-like';
import { SessionRedirectService } from './session-redirect.service';

const FAKE_ALERT_EMITTER = 'FakeAlerts';

@Injectable({
  providedIn: 'root',
})
export class AlertsService {
  private readonly _alerts = signal<AlertDto[]>([]);
  readonly alerts = this._alerts.asReadonly();

  private readonly _refreshCounter = signal(0); // simple counter trigger
  readonly refreshEvents = this._refreshCounter.asReadonly();

  private readonly hubPath = 'alerts-hub';
  private readonly hubConnection: HubConnectionLike;

  constructor() {
    const sessionRedirect = inject(SessionRedirectService);
    this.hubConnection = inject(HubConnectionFactory).create({
      url: `${inject(ApiConfiguration).rootUrl}${this.hubPath}`,
      log: injectLogger('Alerts'),
      retryPolicy: new RetryPolicy({ initialDelayMs: 1_000, maxDelayMs: 30_000 }),
      // the hub sends every current alert again on (re)connect (AlertsHub.OnConnectedAsync)
      onReconnecting: () => this._alerts.set([]),
      onUnauthorized: () => sessionRedirect.redirectToLogin(),
    });
    this.addEventListeners();
    this.hubConnection.start();

    // dev only: a console handle to test the bell from any page (todFakeAlerts.add(12), todFakeAlerts.clear())
    if (isDevMode()) {
      (window as unknown as Record<string, unknown>)['todFakeAlerts'] = {
        add: (count = 1) => this.addFakeAlerts(count),
        clear: () => this.clearFakeAlerts(),
      };
    }
  }

  // dev only (does nothing in a production build): adds fake alerts, under their own emitter so the real ones are never
  // touched; a reconnect of the hub clears them with the rest
  addFakeAlerts(count: number): void {
    if (!isDevMode()) return;

    const severities = ['Error', 'Warning', 'Info'];
    const start = this._alerts().filter((x) => x.emitter === FAKE_ALERT_EMITTER).length;
    const fakes = Array.from({ length: Math.max(0, count) }, (_, i): AlertDto => {
      const n = start + i + 1;
      return {
        category: 'Fake',
        emitter: FAKE_ALERT_EMITTER,
        emitterKey: [`fake-${n}`],
        message: `Fake alert #${n}, added to test the bell`,
        severity: severities[(n - 1) % severities.length],
      };
    });
    this._alerts.update((list) => [...list, ...fakes]);
  }

  // dev only: removes the fake alerts; the real ones stay
  clearFakeAlerts(): void {
    if (!isDevMode()) return;

    this._alerts.update((list) => list.filter((x) => x.emitter !== FAKE_ALERT_EMITTER));
  }

  getAlerts(): AlertDto[] {
    return this._alerts();
  }

  triggerRefresh(): void {
    this._refreshCounter.update((v) => v + 1);
  }

  private addEventListeners() {
    this.hubConnection.on('ReceiveAddedAlert', (alert: AlertDto) => {
      this.addAlert(alert);
    });

    this.hubConnection.on('ReceiveRemovedAlert', (alert: AlertDto) => {
      this.removeAlert(alert);
    });
  }

  private addAlert(alert: AlertDto) {
    this._alerts.update((list) => [...list, alert]);
  }

  private removeAlert(alert: AlertDto) {
    this._alerts.update((list) => list.filter((a) => a.emitter !== alert.emitter || a.emitterKey !== alert.emitterKey));
  }
}
