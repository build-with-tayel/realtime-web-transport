import assert from 'node:assert/strict';
import { setTimeout as delay } from 'node:timers/promises';

const apiUrl = (process.env.API_BASE_URL ?? 'http://localhost:5069').replace(/\/+$/, '');
const socketUrl = process.env.WS_FALLBACK_URL ?? `${apiUrl.replace(/^http/, 'ws')}/ws-fallback`;
const sockets = [];

async function request(path, method = 'GET') {
  const response = await fetch(`${apiUrl}${path}`, { method, signal: AbortSignal.timeout(10000) });
  assert.ok(response.ok, `${method} ${path} returned ${response.status}`);
  return response.json();
}

function subscribe(orderId) {
  const socket = new WebSocket(socketUrl);
  sockets.push(socket);
  const watcher = { socket, messages: [], error: null, closeCode: null };

  socket.addEventListener('open', () => socket.send(JSON.stringify({ type: 'subscribe', orderId })));
  socket.addEventListener('message', event => {
    try {
      const message = JSON.parse(event.data);
      assert.equal(message.type, 'status');
      assert.equal(message.orderId, orderId);
      assert.equal(message.version, watcher.messages.length);
      watcher.messages.push(message);
    } catch (error) {
      watcher.error = error;
    }
  });
  socket.addEventListener('error', () => { watcher.error = new Error('WebSocket fallback connection failed'); });
  socket.addEventListener('close', event => { watcher.closeCode = event.code; });

  return watcher;
}

async function waitFor(watcher, predicate, description) {
  const deadline = Date.now() + 10000;
  while (!predicate()) {
    if (watcher.error) throw watcher.error;
    if (Date.now() >= deadline) throw new Error(`Timed out waiting for ${description}`);
    await delay(25);
  }
  if (watcher.error) throw watcher.error;
}

async function advance(orderId, watcher, version, status) {
  const advanced = await request(`/orders/${orderId}/advance`, 'POST');
  assert.equal(advanced.version, version);
  assert.equal(advanced.status, status);
  await waitFor(watcher, () => watcher.messages.length > version, `${orderId} version ${version}`);
  assert.equal(watcher.messages[version].status, status);
}

try {
  assert.equal((await request('/health')).status, 'Healthy');
  const transport = await request('/transport');
  assert.ok(transport.protocol);
  if (process.env.EXPECT_WEBTRANSPORT_ENABLED !== undefined) {
    assert.equal(transport.webTransportEnabled, process.env.EXPECT_WEBTRANSPORT_ENABLED === 'true');
  }

  const first = await request('/orders', 'POST');
  const second = await request('/orders', 'POST');
  assert.notEqual(first.id, second.id);
  const firstWatcher = subscribe(first.id);
  const secondWatcher = subscribe(second.id);
  await waitFor(firstWatcher, () => firstWatcher.messages.length === 1, 'first initial snapshot');
  await waitFor(secondWatcher, () => secondWatcher.messages.length === 1, 'second initial snapshot');
  assert.equal(firstWatcher.messages[0].status, 'Placed');
  assert.equal(secondWatcher.messages[0].status, 'Placed');

  const statuses = ['Preparing', 'OnTheWay', 'Delivered'];
  for (const [index, status] of statuses.entries()) {
    await advance(first.id, firstWatcher, index + 1, status);
    assert.equal(secondWatcher.messages.length, index + 1);
    await advance(second.id, secondWatcher, index + 1, status);
  }

  for (const watcher of [firstWatcher, secondWatcher]) {
    await waitFor(watcher, () => watcher.closeCode !== null, 'normal close');
    assert.equal(watcher.closeCode, 1000);
    assert.deepEqual(watcher.messages.map(message => message.version), [0, 1, 2, 3]);
  }

  console.log(JSON.stringify({
    transport: 'websocket_fallback',
    upgrade: 'connected',
    restProtocol: transport.protocol,
    webTransportEnabled: transport.webTransportEnabled,
    ordersVerified: 2,
    versions: [0, 1, 2, 3],
    closeCode: 1000,
  }));
} finally {
  for (const socket of sockets) {
    if (socket.readyState < WebSocket.CLOSING) socket.close();
  }
}
