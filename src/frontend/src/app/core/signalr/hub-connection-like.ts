import { Signal } from '@angular/core';

// what the hub owners (alerts, scan on demand) use of a hub connection; ResilientHubConnection is the real one, the
// demo build has one that never connects
export interface HubConnectionLike {
  readonly isConnected: Signal<boolean>;

  // registers a handler for a hub method; call before start()
  on(methodName: string, handler: (...args: any[]) => void): void;

  // connects (the real one retries until it is stopped)
  start(): void;

  // disconnects for good
  stop(): Promise<void>;
}
