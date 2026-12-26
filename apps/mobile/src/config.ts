const configuredApiUrl = process.env.EXPO_PUBLIC_API_URL;
if (!configuredApiUrl) {
  throw new Error('EXPO_PUBLIC_API_URL is required. Copy .env.example to .env.local.');
}

const apiUrl = new URL(configuredApiUrl);
if (!['http:', 'https:'].includes(apiUrl.protocol) ||
    apiUrl.username || apiUrl.password || apiUrl.search || apiUrl.hash) {
  throw new Error('EXPO_PUBLIC_API_URL must be an HTTP(S) base URL without credentials, a query or fragment.');
}

const apiBaseUrl = apiUrl.toString().replace(/\/+$/, '');
const socketUrl = new URL(
  process.env.EXPO_PUBLIC_WS_FALLBACK_URL || `${apiBaseUrl.replace(/^http/, 'ws')}/ws-fallback`,
);
if (!['ws:', 'wss:'].includes(socketUrl.protocol) ||
    socketUrl.username || socketUrl.password || socketUrl.search || socketUrl.hash) {
  throw new Error('EXPO_PUBLIC_WS_FALLBACK_URL must be a WS(S) URL without credentials, a query or fragment.');
}

export const config = {
  apiBaseUrl,
  socketUrl: socketUrl.toString(),
} as const;
