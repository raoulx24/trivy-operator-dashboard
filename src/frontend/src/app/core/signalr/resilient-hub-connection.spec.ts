import { HttpError, HubConnection, HubConnectionBuilder, IRetryPolicy } from '@microsoft/signalr';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { RetryPolicy } from '@shared/utils/retry-policy.utils';
import { ResilientHubConnection, ResilientHubConnectionOptions } from './resilient-hub-connection';

// the SignalR connection under ours: the spec makes its starts fail, and raises its events
class FakeSignalR {
  readonly start = vi.fn(async () => undefined as void);
  readonly stop = vi.fn(async () => undefined as void);
  readonly on = vi.fn();
  reconnecting: (error?: Error) => void = () => undefined;
  reconnected: () => void = () => undefined;
  close: (error?: Error) => void = () => undefined;

  onreconnecting(callback: (error?: Error) => void) {
    this.reconnecting = callback;
  }
  onreconnected(callback: () => void) {
    this.reconnected = callback;
  }
  onclose(callback: (error?: Error) => void) {
    this.close = callback;
  }
}

describe('ResilientHubConnection', () => {
  const down = new Error('down');
  // as SignalR reports a failed negotiate: only the message of the HttpError is left
  const negotiate401 = new Error("Failed to complete negotiation with the server: Error: Status code '401'");
  const log = { debug: vi.fn(), info: vi.fn(), warn: vi.fn(), error: vi.fn() };
  const callbacks = { onConnected: vi.fn(), onReconnecting: vi.fn(), onUnauthorized: vi.fn() };

  let signalR: FakeSignalR;
  let reconnectPolicy: IRetryPolicy;

  // retries after 100, 200, 400... ms
  const create = (options: Partial<ResilientHubConnectionOptions> = {}, maxRetries = Infinity) =>
    new ResilientHubConnection({
      url: 'http://localhost/hub',
      log,
      retryPolicy: new RetryPolicy({ initialDelayMs: 100, multiplier: 2, jitter: 'none', maxRetries }),
      ...callbacks,
      ...options,
    });
  // lets the pending promises (and the timers due in that time) run
  const pass = (ms = 0) => vi.advanceTimersByTimeAsync(ms);

  beforeEach(() => {
    vi.useFakeTimers();
    vi.clearAllMocks();
    signalR = new FakeSignalR();
    vi.spyOn(HubConnectionBuilder.prototype, 'build').mockImplementation(() => signalR as unknown as HubConnection);
    vi.spyOn(HubConnectionBuilder.prototype, 'withAutomaticReconnect').mockImplementation(function (
      this: HubConnectionBuilder,
      policy?: unknown,
    ) {
      reconnectPolicy = policy as IRetryPolicy;
      return this;
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  describe('the first start', () => {
    it('connects, and says so', async () => {
      const hub = create();
      expect(hub.isConnected()).toBe(false);

      hub.start();
      await pass();

      expect(hub.isConnected()).toBe(true);
      expect(callbacks.onConnected).toHaveBeenCalledOnce();
    });

    it('is retried, waiting longer each time, until it works', async () => {
      signalR.start.mockRejectedValueOnce(down).mockRejectedValueOnce(down);
      const hub = create();
      hub.start();

      await pass(99);
      expect(signalR.start).toHaveBeenCalledTimes(1);
      await pass(1);
      expect(signalR.start).toHaveBeenCalledTimes(2);
      await pass(199);
      expect(signalR.start).toHaveBeenCalledTimes(2);
      await pass(1);

      expect(signalR.start).toHaveBeenCalledTimes(3);
      expect(hub.isConnected()).toBe(true);
      expect(callbacks.onConnected).toHaveBeenCalledOnce();
    });

    it('gives up when the policy says so, always with an error toast', async () => {
      signalR.start.mockRejectedValue(down);
      create({}, 1).start();
      await pass(10_000);

      expect(signalR.start).toHaveBeenCalledTimes(2);
      expect(log.error).toHaveBeenCalledExactlyOnceWith('Giving up connecting.', { error: down, toast: true });
    });
  });

  describe('a dropped connection', () => {
    it('says when it drops and when it is back', async () => {
      const hub = create();
      hub.start();
      await pass();

      signalR.reconnecting(down);
      expect(hub.isConnected()).toBe(false);
      expect(callbacks.onReconnecting).toHaveBeenCalledOnce();

      signalR.reconnected();
      expect(hub.isConnected()).toBe(true);
      expect(callbacks.onConnected).toHaveBeenCalledTimes(2);
    });

    it('reconnects with the same policy', () => {
      create();
      const delay = (previousRetryCount: number) =>
        reconnectPolicy.nextRetryDelayInMilliseconds({ previousRetryCount, elapsedMilliseconds: 0, retryReason: down });

      expect([0, 1, 2].map(delay)).toEqual([100, 200, 400]);
    });

    it('starts over when it closes with an error', async () => {
      const hub = create();
      hub.start();
      await pass();

      signalR.close(down);
      expect(hub.isConnected()).toBe(false);
      await pass();

      expect(signalR.start).toHaveBeenCalledTimes(2);
      expect(hub.isConnected()).toBe(true);
    });
  });

  describe('stop', () => {
    it('ends the connection for good', async () => {
      const hub = create();
      hub.start();
      await pass();
      await hub.stop();
      signalR.close();
      await pass(10_000);

      expect(signalR.stop).toHaveBeenCalledOnce();
      expect(signalR.start).toHaveBeenCalledOnce();
      expect(hub.isConnected()).toBe(false);
    });

    it('ends the retries of the start', async () => {
      signalR.start.mockRejectedValue(down);
      const hub = create();
      hub.start();
      await pass();
      await hub.stop();
      await pass(10_000);

      expect(signalR.start).toHaveBeenCalledOnce();
    });
  });

  describe('a 401', () => {
    it.each([
      ['as an HttpError', new HttpError('Unauthorized', 401)],
      ['in the message of a failed negotiate', negotiate401],
    ])('at the start, %s: no retry, no toast', async (_, error) => {
      signalR.start.mockRejectedValue(error);
      create().start();
      await pass(10_000);

      expect(signalR.start).toHaveBeenCalledOnce();
      expect(callbacks.onUnauthorized).toHaveBeenCalledOnce();
      expect(log.warn).not.toHaveBeenCalled();
      expect(log.error).not.toHaveBeenCalled();
    });

    it('at a reconnect: it stops, does not start over, and says it once', async () => {
      create().start();
      await pass();
      const context = { previousRetryCount: 0, elapsedMilliseconds: 0, retryReason: negotiate401 };

      expect(reconnectPolicy.nextRetryDelayInMilliseconds(context)).toBeNull();
      expect(reconnectPolicy.nextRetryDelayInMilliseconds(context)).toBeNull();
      signalR.close(negotiate401);
      await pass(10_000);

      expect(callbacks.onUnauthorized).toHaveBeenCalledOnce();
      expect(signalR.start).toHaveBeenCalledOnce();
    });

    it('is not any other HTTP error', async () => {
      signalR.start.mockRejectedValueOnce(new HttpError('Forbidden', 403));
      create().start();
      await pass(100);

      expect(callbacks.onUnauthorized).not.toHaveBeenCalled();
      expect(signalR.start).toHaveBeenCalledTimes(2);
    });
  });

  describe('the toasts', () => {
    it('come from the third failure in a row on; the ones before are only debug', async () => {
      signalR.start.mockRejectedValue(down);
      create().start();
      await pass(100);
      expect(log.debug).toHaveBeenCalledTimes(2);
      expect(log.warn).not.toHaveBeenCalled();

      await pass(200);
      expect(log.warn).toHaveBeenCalledOnce();
      expect(log.warn.mock.calls[0][1]).toMatchObject({ toast: true });
    });

    it('count again from zero after a connection', async () => {
      signalR.start.mockRejectedValueOnce(down).mockRejectedValueOnce(down);
      create().start();
      await pass(300);

      for (let i = 0; i < 3; i++) {
        signalR.reconnecting(down);
        signalR.reconnected();
      }

      expect(log.warn).not.toHaveBeenCalled();
    });

    it('never come from a quiet connection, not even when it gives up', async () => {
      signalR.start.mockRejectedValue(down);
      create({ isQuiet: true }, 5).start();
      await pass(60_000);

      expect(signalR.start).toHaveBeenCalledTimes(6);
      expect(log.warn).not.toHaveBeenCalled();
      expect(log.error).not.toHaveBeenCalled();
    });
  });

  it('passes the handlers to the connection', () => {
    const handler = vi.fn();
    create().on('Changed', handler);

    expect(signalR.on).toHaveBeenCalledWith('Changed', handler);
  });
});
