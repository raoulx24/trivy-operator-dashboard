import { Injectable, signal } from '@angular/core';

import { HubConnectionFactory } from '@core/signalr/hub-connection-factory';
import { HubConnectionLike } from '@core/signalr/hub-connection-like';
import { ResilientHubConnectionOptions } from '@core/signalr/resilient-hub-connection';

// a hub connection the spec drives: it connects, drops and receives messages only when told
export class FakeHubConnection implements HubConnectionLike {
  private readonly handlers = new Map<string, ((...args: any[]) => void)[]>();
  private readonly _isConnected = signal(false);
  readonly isConnected = this._isConnected.asReadonly();
  isStarted = false;

  constructor(readonly options: ResilientHubConnectionOptions) {}

  on(methodName: string, handler: (...args: any[]) => void): void {
    this.handlers.set(methodName, [...(this.handlers.get(methodName) ?? []), handler]);
  }

  start(): void {
    this.isStarted = true;
  }

  async stop(): Promise<void> {
    this.isStarted = false;
    this._isConnected.set(false);
  }

  // --- for the spec ---

  // a message from the server; the arguments are copied through JSON, as the real ones are never the same objects twice
  receive(methodName: string, ...args: unknown[]): void {
    const received = JSON.parse(JSON.stringify(args)) as unknown[];
    this.handlers.get(methodName)?.forEach((handler) => handler(...received));
  }

  connect(): void {
    this._isConnected.set(true);
    this.options.onConnected?.();
  }

  drop(): void {
    this._isConnected.set(false);
    this.options.onReconnecting?.();
  }
}

// { provide: HubConnectionFactory, useClass: FakeHubConnectionFactory }; the connections made are in created
@Injectable()
export class FakeHubConnectionFactory extends HubConnectionFactory {
  readonly created: FakeHubConnection[] = [];

  create(options: ResilientHubConnectionOptions): FakeHubConnection {
    const connection = new FakeHubConnection(options);
    this.created.push(connection);
    return connection;
  }
}
