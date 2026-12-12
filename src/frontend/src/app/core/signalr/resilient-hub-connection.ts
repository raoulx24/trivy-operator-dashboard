import { Signal, signal } from '@angular/core';
import { HttpError, HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import { RetryPolicy } from '@shared/utils/retry-policy.utils';
import { BoundLogger } from '../logging/log.service';
import { HubConnectionLike } from './hub-connection-like';

export interface ResilientHubConnectionOptions {
  // the full url of the hub (the api root + the hub path, so it also works under an ingress path)
  url: string;
  log: BoundLogger;
  retryPolicy?: RetryPolicy;
  // true: every connection message goes to debug, without a toast (e.g. when another hub already reports that the
  // server is unreachable: the alerts hub)
  isQuiet?: boolean;
  // connection problems are only toasted once this many consecutive failures happened (a short blip stays at debug);
  // the count restarts after every successful (re)connect. Default 3.
  toastAfterFailures?: number;
  // the connection dropped and automatic reconnect started (e.g. clear what the hub keeps up to date)
  onReconnecting?: () => void;
  // after the first start and after every reconnect: events sent meanwhile are lost, so reload what the hub tracks
  onConnected?: () => void;
  // the backend answered 401 (the session is gone): the connection stops for good (no retries, no toasts) and this
  // is called, e.g. to sign in again
  onUnauthorized?: () => void;
}

/**
 * A SignalR connection that keeps itself up:
 * - the first start() is retried (withAutomaticReconnect does not cover a failed first start);
 * - a dropped connection reconnects automatically, with the same retry policy;
 * - when automatic reconnect gives up (close with an error), it starts over;
 * - a 401 (start or reconnect) stops it and calls onUnauthorized.
 * The owner registers its handlers with on() before start().
 */
export class ResilientHubConnection implements HubConnectionLike {
  private readonly connection: HubConnection;
  private readonly retryPolicy: RetryPolicy;
  private readonly isQuiet: boolean;
  private readonly _isConnected = signal<boolean>(false);
  private readonly toastAfterFailures: number;
  private failureCount = 0;
  private isStopped = false;

  readonly isConnected: Signal<boolean> = this._isConnected.asReadonly();

  constructor(private readonly options: ResilientHubConnectionOptions) {
    this.retryPolicy = options.retryPolicy ?? new RetryPolicy({ initialDelayMs: 1_000, maxDelayMs: 30_000 });
    this.isQuiet = options.isQuiet ?? false;
    this.toastAfterFailures = options.toastAfterFailures ?? 3;

    this.connection = new HubConnectionBuilder()
      .withUrl(options.url)
      .configureLogging(LogLevel.Information)
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (ctx) => {
          // null ends the automatic reconnect; onclose then sees isStopped and does not start over
          if (ResilientHubConnection.isUnauthorized(ctx.retryReason)) {
            this.handleUnauthorized();
            return null;
          }
          return this.retryPolicy.delayFor(ctx.previousRetryCount);
        },
      })
      .build();

    this.connection.onreconnecting((error) => {
      this._isConnected.set(false);
      this.report('warn', 'Connection lost. Reconnecting.', { error });
      options.onReconnecting?.();
    });

    this.connection.onreconnected(() => {
      this.failureCount = 0;
      this._isConnected.set(true);
      options.onConnected?.();
    });

    this.connection.onclose((error) => {
      this._isConnected.set(false);
      // stopped (stop() or a 401): no error toast, the owner knows why
      // it starts over right away, so it is a retry like the others: a warning, not a sticky error
      if (error && !this.isStopped) this.report('warn', 'Connection closed.', { error });
      else options.log.info('Connection closed.');
      // closed with an error: automatic reconnect gave up; a plain stop() passes no error
      if (error && !this.isStopped) this.startWithRetry();
    });
  }

  on(methodName: string, handler: (...args: any[]) => void): void {
    this.connection.on(methodName, handler);
  }

  start(): void {
    this.isStopped = false;
    void this.startWithRetry();
  }

  async stop(): Promise<void> {
    this.isStopped = true;
    await this.connection.stop();
  }

  private async startWithRetry(attempt = 0): Promise<void> {
    if (this.isStopped) {
      return;
    }

    try {
      await this.connection.start();
      this.failureCount = 0;
      this._isConnected.set(true);
      this.options.onConnected?.();
    } catch (err) {
      if (ResilientHubConnection.isUnauthorized(err)) {
        this.handleUnauthorized();
        return;
      }

      const delay = this.retryPolicy.delayFor(attempt);
      if (delay === null) {
        // final: no more retries follow, so it is never deferred
        this.report('error', 'Giving up connecting.', { error: err }, true);
        return;
      }
      this.report('warn', 'Connection error, retrying.', { error: err, data: { delayMs: Math.round(delay) } });
      setTimeout(() => this.startWithRetry(attempt + 1), delay);
    }
  }

  private handleUnauthorized(): void {
    if (this.isStopped) {
      return;
    }
    this.isStopped = true;
    this.options.log.info('Not signed in (401); connection stopped.');
    this.options.onUnauthorized?.();
  }

  // a failed negotiate is wrapped in a FailedToNegotiateWithServerError that keeps only the message of the HttpError
  // ("...Unauthorized: Status code '401'"), hence the message check
  private static isUnauthorized(error: unknown): boolean {
    if (error instanceof HttpError) {
      return error.statusCode === 401;
    }
    return error instanceof Error && error.message.includes("Status code '401'");
  }

  // a connection problem: counted; toasted at its level only from the n-th consecutive failure on (or when final),
  // before that, and always when quiet, only debug
  private report(
    level: 'warn' | 'error',
    message: string,
    options: { error?: unknown; data?: Record<string, unknown> },
    isFinal = false,
  ) {
    this.failureCount++;
    if (!this.isQuiet && (isFinal || this.failureCount >= this.toastAfterFailures)) {
      this.options.log[level](message, { ...options, toast: true });
    } else {
      this.options.log.debug(message, { ...options, toast: false });
    }
  }
}
