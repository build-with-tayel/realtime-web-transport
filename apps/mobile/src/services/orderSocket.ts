import { isOrder, type Order } from '../types/orders';

export type ConnectionState = 'connecting' | 'connected' | 'reconnecting' | 'failed';

type SocketHandlers = {
  onOrder: (order: Order) => void;
  onConnectionState: (state: ConnectionState) => void;
  onError: (message: string | null) => void;
};

type AttemptResult = 'delivered' | 'retry' | 'failed' | 'cancelled';

const initialRetryMs = 1000;
const maximumRetryMs = 10000;
const snapshotTimeoutMs = 10000;

export async function followOrderSocket(
  url: string,
  orderId: string,
  signal: AbortSignal,
  handlers: SocketHandlers,
): Promise<void> {
  let retryMs = initialRetryMs;

  while (!signal.aborted) {
    try {
      const result = await connectOnce(url, orderId, signal, {
        ...handlers,
        onOrder: (order) => {
          retryMs = initialRetryMs;
          handlers.onOrder(order);
        },
      });
      if (result !== 'retry' || signal.aborted) return;
    } catch (error) {
      if (signal.aborted) return;
      handlers.onError(error instanceof Error ? error.message : 'WebSocket connection failed.');
    }

    if (signal.aborted) return;
    handlers.onConnectionState('reconnecting');
    await waitForRetry(retryMs, signal);
    retryMs = Math.min(maximumRetryMs, retryMs * 2);
  }
}

function connectOnce(
  url: string,
  orderId: string,
  signal: AbortSignal,
  handlers: SocketHandlers,
): Promise<AttemptResult> {
  return new Promise((resolve) => {
    const socket = new WebSocket(url);
    let finished = false;
    const abort = () => finish('cancelled');
    const timeout = setTimeout(() => fail('Timed out waiting for the order snapshot.'), snapshotTimeoutMs);

    function finish(result: AttemptResult) {
      if (finished) return;
      finished = true;
      clearTimeout(timeout);
      signal.removeEventListener('abort', abort);
      socket.onopen = null;
      socket.onmessage = null;
      socket.onerror = null;
      socket.onclose = null;

      try {
        if (socket.readyState === WebSocket.CONNECTING || socket.readyState === WebSocket.OPEN) {
          socket.close(1000);
        }
      } catch {
        // The native socket may already be closing.
      } finally {
        resolve(result);
      }
    }

    function fail(message: string, permanent = false) {
      if (!finished && !signal.aborted) {
        handlers.onError(message);
        if (permanent) handlers.onConnectionState('failed');
      }
      finish(permanent ? 'failed' : 'retry');
    }

    socket.onopen = () => {
      if (signal.aborted) {
        finish('cancelled');
        return;
      }
      try {
        socket.send(JSON.stringify({ type: 'subscribe', orderId }));
      } catch {
        fail('Could not subscribe to the order.');
      }
    };

    socket.onmessage = ({ data }) => {
      if (finished || signal.aborted) return;

      try {
        if (typeof data !== 'string') throw new Error('Non-text WebSocket message.');
        const message = JSON.parse(data);
        if (message.type === 'error') {
          fail(typeof message.message === 'string' ? message.message : 'The server rejected the subscription.', true);
          return;
        }

        const order = {
          id: message.orderId,
          status: message.status,
          updatedAt: message.updatedAt,
          version: message.version,
        };
        if (message.type !== 'status' || !isOrder(order) || order.id !== orderId) {
          fail('Received an invalid order update.');
          return;
        }

        clearTimeout(timeout);
        handlers.onError(null);
        handlers.onConnectionState('connected');
        handlers.onOrder(order);
        if (order.status === 'Delivered') finish('delivered');
      } catch {
        fail('Received an invalid WebSocket message.');
      }
    };

    socket.onerror = () => fail('WebSocket fallback connection failed.');
    socket.onclose = () => fail('WebSocket fallback disconnected.');
    signal.addEventListener('abort', abort, { once: true });
    if (signal.aborted) abort();
  });
}

function waitForRetry(milliseconds: number, signal: AbortSignal): Promise<void> {
  return new Promise((resolve) => {
    const finish = () => {
      clearTimeout(timer);
      signal.removeEventListener('abort', finish);
      resolve();
    };
    const timer = setTimeout(finish, milliseconds);
    signal.addEventListener('abort', finish, { once: true });
    if (signal.aborted) finish();
  });
}
