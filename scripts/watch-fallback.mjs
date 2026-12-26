const orderId = process.argv[2];
if (!orderId) {
  throw new Error('Usage: node scripts/watch-fallback.mjs <order-id>');
}

const url = process.env.WS_FALLBACK_URL ?? 'ws://localhost:5069/ws-fallback';
const socket = new WebSocket(url);
let version = -1;
let delivered = false;

const timeout = setTimeout(() => {
  console.error('Timed out waiting for delivery.');
  process.exitCode = 1;
  socket.close();
}, 120000);

socket.addEventListener('open', () => {
  console.log('Connected (WebSocket fallback)');
  socket.send(JSON.stringify({ type: 'subscribe', orderId }));
});

socket.addEventListener('message', event => {
  try {
    const message = JSON.parse(event.data);
    console.log(JSON.stringify(message));

    if (message.type === 'error') {
      process.exitCode = 1;
      socket.close();
      return;
    }

    if (message.type !== 'status' || message.orderId !== orderId ||
        !Number.isSafeInteger(message.version) || message.version <= version) {
      throw new Error('Unexpected or stale status message.');
    }

    version = message.version;
    delivered = message.status === 'Delivered';
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
    socket.close();
  }
});

socket.addEventListener('error', () => {
  console.error('WebSocket fallback connection failed.');
  process.exitCode = 1;
  clearTimeout(timeout);
});

socket.addEventListener('close', event => {
  clearTimeout(timeout);
  if (!delivered || event.code !== 1000) process.exitCode = 1;
  console.log(`Closed (${event.code})`);
});
