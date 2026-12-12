import { signal } from '@angular/core';

import { HubConnectionFactory } from '@core/signalr/hub-connection-factory';
import { HubConnectionLike } from '@core/signalr/hub-connection-like';
import { ResilientHubConnectionOptions } from '@core/signalr/resilient-hub-connection';

// a hub that never connects: there is no server in the demo
class NoopHubConnection implements HubConnectionLike {
  readonly isConnected = signal(false).asReadonly();

  on(): void {
    // nothing is ever sent
  }

  start(): void {
    // nothing to connect to
  }

  async stop(): Promise<void> {
    // never started
  }
}

export class NoopHubConnectionFactory extends HubConnectionFactory {
  create(_options: ResilientHubConnectionOptions): HubConnectionLike {
    return new NoopHubConnection();
  }
}
