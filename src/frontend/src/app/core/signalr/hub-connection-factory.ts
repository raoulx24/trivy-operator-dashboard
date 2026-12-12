import { Injectable } from '@angular/core';

import { HubConnectionLike } from './hub-connection-like';
import { ResilientHubConnection, ResilientHubConnectionOptions } from './resilient-hub-connection';

// builds the hub connections; the seam that lets the demo build swap in connections that never connect
@Injectable({
  providedIn: 'root',
  useFactory: () => new ResilientHubConnectionFactory(),
})
export abstract class HubConnectionFactory {
  abstract create(options: ResilientHubConnectionOptions): HubConnectionLike;
}

class ResilientHubConnectionFactory extends HubConnectionFactory {
  create(options: ResilientHubConnectionOptions): HubConnectionLike {
    return new ResilientHubConnection(options);
  }
}
