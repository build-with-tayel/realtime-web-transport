import assert from 'node:assert/strict';
import { chromium } from 'playwright';

const apiUrl = (process.env.API_BASE_URL ?? 'http://localhost:5069').replace(/\/+$/, '');
const diagnostic = await (await fetch(`${apiUrl}/transport`, { signal: AbortSignal.timeout(10000) })).json();
assert.equal(diagnostic.quicSupported, true, 'Native smoke requires QUIC.');
assert.equal(diagnostic.webTransportEnabled, true, 'Enable local experimental WebTransport.');
const config = await (await fetch(`${apiUrl}/webtransport-config`, { signal: AbortSignal.timeout(10000) })).json();
assert.equal(new URL(config.url).protocol, 'https:');
assert.equal(Buffer.from(config.certificateHash, 'base64').length, 32);

const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_BROWSER_CHANNEL ?? 'chromium',
  headless: true,
});
try {
  const page = await browser.newPage();
  await page.goto(`${apiUrl}/webtransport-demo`);
  const response = await page.request.post(`${apiUrl}/orders`);
  assert.ok(response.ok());
  const order = await response.json();

  await page.getByRole('textbox', { name: 'Order ID' }).fill(order.id);
  await page.getByRole('button', { name: 'Connect', exact: true }).click();
  await page.getByText('Connected (HTTP/3 WebTransport)', { exact: true }).waitFor({ timeout: 15000 });

  const messages = page.locator('#messages');
  await messages.getByText('Placed', { exact: false }).waitFor({ timeout: 5000 });
  for (const status of ['Preparing', 'OnTheWay', 'Delivered']) {
    const advanced = await page.request.post(`${apiUrl}/orders/${order.id}/advance`);
    assert.ok(advanced.ok());
    await messages.getByText(status, { exact: false }).waitFor({ timeout: 5000 });
  }

  await page.getByText('Completed', { exact: true }).waitFor({ timeout: 8000 });
  const snapshots = (await messages.innerText()).trim().split('\n').map(line => JSON.parse(line));
  assert.deepEqual(snapshots.map(message => message.version), [0, 1, 2, 3]);
  assert.deepEqual(snapshots.map(message => message.status), ['Placed', 'Preparing', 'OnTheWay', 'Delivered']);
  assert.ok(snapshots.every(message => message.type === 'status' && message.orderId === order.id));

  console.log(JSON.stringify({
    transport: 'webtransport',
    protocol: 'HTTP/3',
    browser: browser.version(),
    versions: [0, 1, 2, 3],
    completed: true,
  }));
} finally {
  await browser.close();
}
