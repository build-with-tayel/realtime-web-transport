# Realtime WebTransport

An educational order tracker exploring WebTransport over HTTP/3 and a separately identified WebSocket fallback for mobile clients.

## Capability spike

Verified on December 26, 2026, using macOS 26.2 on arm64, .NET SDK 11.0.101, ASP.NET Core 11.0.1, MsQuic 2.6.5, Chrome 159.0.8154.113 and Expo SDK 58 / React Native 0.88.2 on an iPhone 17 Pro simulator.

| Capability | Evidence | Result |
| --- | --- | --- |
| .NET QUIC | `QuicListener.IsSupported`, `QuicConnection.IsSupported` | Both returned true with MsQuic installed and its library path configured. |
| HTTP/3 and TLS | Exact HTTP/3 .NET client request to `/transport` | HTTP/3.0, HTTPS true. |
| Kestrel WebTransport | Experimental feature switch, Chrome WebTransport API, server-initiated stream | Chrome received `webtransport-ok`; backend reported HTTP/3 and WebTransport true. |
| Expo Go | Native JavaScript capability probe on iOS | `WebTransport: undefined`, `WebSocket: function`, `Fetch: function`. |
| Azure App Service | Documented HTTP/2 configuration and frontend architecture | Native WebTransport ingress remains unverified. App Service is suitable for the separately named WebSocket fallback. |

Kestrel's WebTransport API is experimental and has known compatibility limitations with some standards-based clients. The Chrome spike proves one server-initiated unidirectional stream on a local HTTP/3 session. The order demo also verifies a client-initiated bidirectional subscribe stream and server-initiated status stream. Datagram delivery, other clients, native Expo libraries and live Azure hosting require additional verification.

### Local transport decision

- **WebTransport:** browser demo over HTTP/3, using the experimental Kestrel feature. The endpoint is enabled in Development with QUIC available.
- **WebSocket fallback:** native Expo order tracking through the `/ws-fallback` endpoint, with independent connection labels and diagnostics. The Expo app displays a capability badge and live progress.
- **Azure:** plan the fallback hosting path. Native WebTransport requires a separately validated hosting path with end-to-end UDP/QUIC support. Cloud deployment remains deferred.

Both endpoints consume the same order snapshots and message contract through a per-order subscription registry.

References: [Kestrel HTTP/3](https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/http3), [MsQuic platform requirements](https://learn.microsoft.com/dotnet/fundamentals/networking/quic/quic-overview), [Kestrel WebTransport sample](https://github.com/dotnet/aspnetcore/blob/main/docs/WebTransport.md), [WebTransport interoperability issue](https://github.com/dotnet/aspnetcore/issues/70384), [React Native networking](https://reactnative.dev/docs/network), [Azure App Service configuration](https://learn.microsoft.com/azure/app-service/configure-common), [Azure Application Gateway HTTP/3 preview](https://learn.microsoft.com/azure/application-gateway/http3-quic-support).

## Run the backend

Requires .NET SDK 11.0.101 or a newer patch in the same feature band.

On Apple Silicon macOS, install MsQuic and set its library path before starting the backend or probe:

```sh
brew install libmsquic
export DYLD_LIBRARY_PATH="$(brew --prefix libmsquic)/lib"
dotnet run --project spikes/Http3Probe
```

On Linux, install the supported `libmsquic` package for your distribution. Windows requires a supported version with TLS 1.3. See the platform requirements above.

```sh
dotnet build apps/backend/OrderTracker.sln
dotnet run --project apps/backend
```

| Local listener | Protocol |
| --- | --- |
| `http://localhost:5069` | HTTP/1.1 REST helpers and WebSocket fallback |
| `https://localhost:7069` | TLS with HTTP/1.1, HTTP/2 and HTTP/3 when QUIC is available |

When experimental WebTransport is enabled in Development, the backend generates an in-memory ECDSA certificate valid for ten days with a new SHA-256 fingerprint on each start. Use the printed fingerprint for exact certificate pinning. This also avoids the TLS handshake failure observed with the default RSA development certificate on the tested macOS/MsQuic setup. On systems without QUIC, Kestrel uses its ordinary HTTPS development certificate and TCP HTTP protocols.

### Verify the negotiated HTTP version

```sh
curl -fsS http://localhost:5069/transport
dotnet run --project spikes/Http3Probe -- \
  https://localhost:7069/transport '<Base64 SHA-256 fingerprint printed by the backend>'
```

Expected HTTP/3 output:

```json
{"protocol":"HTTP/3","isHttps":true,"quicSupported":true,"webTransportEnabled":true}
```

The probe uses `RequestVersionExact`, so any protocol downgrade fails the request. The certificate check compares the precise SHA-256 fingerprint.

### Reproduce the browser spike

In a separate terminal with MsQuic available:

```sh
dotnet run --project spikes/WebTransportProbe
```

Open `http://localhost:5079` in Chrome. The page connects to `https://localhost:7079/probe` using the current short-lived certificate's SHA-256 fingerprint, opens a WebTransport session, receives a server-initiated unidirectional stream and displays **Connected: webtransport-ok**. The browser closes the session afterward. The backend logs the negotiated protocol.

The server spike enables the documented experimental feature switch in its isolated localhost process. It generates an in-memory certificate and does not require system trust changes.

### Reproduce the native Expo spike

Create an Expo SDK 58 blank TypeScript project or use the existing SDK 58 mobile scaffold for a temporary local experiment. Copy [ExpoCapability.tsx](spikes/ExpoCapability.tsx) to its `App.tsx` and run `npx expo start --ios` in the temporary project. The screen prints the availability of the three native runtime APIs.

## REST order helpers

```sh
curl -fsS -X POST http://localhost:5069/orders
curl -fsS http://localhost:5069/orders/ORD-0001
curl -fsS -X POST http://localhost:5069/orders/ORD-0001/advance
```

Orders start at Placed (version 0), then advance through Preparing, OnTheWay and Delivered (version 3). Advancing a delivered order returns the terminal snapshot without changing its version. Unknown order IDs return HTTP 404.

## Swagger and streaming demo

Swagger UI is available in Development and Staging at `http://localhost:5069/swagger/index.html` (OpenAPI JSON at `/openapi/v1.json`).

1. Execute `POST /orders` in Swagger and copy the returned order ID.
2. Open [the WebTransport browser demo](http://localhost:5069/webtransport-demo) in Chrome with QUIC enabled. Enter the order ID and connect.
3. In another terminal, start the fallback watcher with Node.js 22+:

   ```sh
   node scripts/watch-fallback.mjs ORD-0001
   ```

   Replace the ID with your newly created order ID. For a deployed HTTPS API, set `WS_FALLBACK_URL=wss://<host>/ws-fallback`.

4. Execute `POST /orders/{id}/advance` three times in Swagger. Both clients receive Placed, Preparing, OnTheWay and Delivered with versions 0–3.
5. Check the backend log for `WebTransport` and `WebSocketFallback` subscription events and a final subscriber count of zero.

The browser uses a local certificate pin supplied by the development endpoint. The WebSocket fallback remains available when QUIC is unavailable.

### Stream experiment

The browser opens a **bidirectional** stream to send its subscription and heartbeat messages. The server opens a **unidirectional** stream to send versioned order snapshots. This experiment verifies real HTTP/3 WebTransport stream creation and delivery.

The installed ASP.NET Core 11.0.1 `IWebTransportSession` API exposes `AcceptStreamAsync`, `OpenUnidirectionalStreamAsync` and `Abort`. It has no public datagram send/receive operation. The experimental Kestrel switch also enables HTTP/3 datagram negotiation; application-level datagram delivery remains deferred. See [IWebTransportSession](https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.http.features.iwebtransportsession) and [datagram support tracking](https://github.com/dotnet/aspnetcore/issues/42784).

## Transport message contract

The transports share UTF-8 JSON messages with explicit discriminators. WebTransport streams delimit messages with a newline; WebSocket sends one JSON object per text message. One subscription per session or socket is supported, and a subscription message is limited to 4 KiB.

Subscribe:

```json
{"type":"subscribe","orderId":"ORD-0001"}
```

Status:

```json
{"type":"status","orderId":"ORD-0001","status":"Preparing","updatedAt":"2026-12-26T12:00:00Z","version":1}
```

Error:

```json
{"type":"error","code":"order_not_found","message":"Order not found."}
```

WebTransport heartbeat (send every five seconds on the open subscribe stream):

```json
{"type":"ping"}
```

The server waits up to ten seconds for the initial subscription, sends the current snapshot and publishes only newer versions for that order. It closes a delivered subscription and unregisters it upon disconnect. WebTransport uses a 15-second heartbeat timeout to bound cleanup even if the experimental implementation delays a close notification. WebSocket uses protocol-level keepalive pings and close handshakes.

Contract records are in [Contracts/Transport](apps/backend/Contracts/Transport). The status and version originate from the in-memory order store.

## Expo mobile application

With the backend running, start the Expo SDK 58 app:

```sh
cd apps/mobile
npm ci
cp .env.example .env.local
npm run ios
```

The app uses the WebSocket fallback capability verified in Expo Go. The native transport badge displays **WebSocket fallback**, while the browser companion demonstrates native WebTransport.

The iOS simulator uses `http://localhost:5069` for REST and `ws://localhost:5069/ws-fallback` for updates. Set `EXPO_PUBLIC_API_URL` and the optional `EXPO_PUBLIC_WS_FALLBACK_URL` in `.env.local`. If the socket URL is omitted, the app derives the WS(S) scheme and fallback path from the API URL. For Android emulators use `10.0.2.2` instead of localhost. For physical devices bind the development HTTP listener to a LAN-accessible address with `Kestrel__Endpoints__Http__Url=http://0.0.0.0:5069` and set both URLs to the computer's LAN address.

1. Tap **Create order**. Each order card shows the status, version, progress and connection state.
2. Advance the order in Swagger using its ID.
3. Observe the four versions through Delivered. The completed order's socket closes automatically.

Each active order opens its own subscription. The client waits for a valid initial snapshot, reconnects with bounded exponential backoff on transport failures, ignores older or duplicate versions, and closes sockets and timers when delivered or unmounted. If the server rejects the order, the card displays Failed and stops retrying. Reconnecting receives the latest snapshot.

Native iOS verification covered all four states, a forced five-second socket interruption with an advance during the outage, a recovered current snapshot and subscriber cleanup after delivery and app termination.

```sh
npm run lint
npx tsc --noEmit
npx expo-doctor
```

## Backend tests

```sh
dotnet test apps/backend/OrderTracker.sln
```

The xUnit project covers message contracts and validation, targeted subscriptions, concurrent advances, terminal state stability, shared stream behavior for both transport kinds, cancellation and actual WebSocket fallback endpoint integration through ASP.NET TestServer. The native HTTP/3 WebTransport endpoint is also exercised by the Chrome browser companion and the capability spike.

## Format and build

```sh
dotnet format apps/backend/OrderTracker.sln --verify-no-changes
dotnet build apps/backend/OrderTracker.sln
dotnet build spikes/WebTransportProbe
dotnet build spikes/Http3Probe
```

## Azure infrastructure and CI/CD

Subscription-scoped Bicep provisions independent dev, staging and prod resource groups with Linux App Service, Application Insights and Log Analytics. Azure hosting supports the explicitly labeled **WebSocket fallback** through the default HTTPS hostname and WSS upgrade. The native WebTransport demonstration remains local until an end-to-end QUIC host is verified.

The CI quality workflow checks pull-request title, description and promotion path, backend build/format/tests, both capability-probe builds, mobile typecheck/lint/Expo Doctor, platform bundles, NuGet and npm dependency audits, and all Bicep environments.

Automated transport checks exercise the WebSocket fallback on a hosted-style HTTP/1.1 listener and native WebTransport over HTTP/3 using MsQuic and Chromium in a separate local CI job.

To run the smoke checks against the running development backend:

```sh
node scripts/smoke-fallback.mjs

npm --prefix scripts ci
cd scripts
npx playwright install --no-shell chromium
cd ..
npm --prefix scripts run smoke:webtransport
```

The fallback smoke verifies two independent orders, all four versions and normal closure. The native smoke checks the experimental endpoint configuration, Chrome-compatible WebTransport connection, all four versions and stream completion. It requires QUIC support. Set `PLAYWRIGHT_BROWSER_CHANNEL=chrome` to use an installed Chrome browser.

Deployment workflows are prepared for dev, staging and prod. Automatic deployment remains disabled. See [Azure deployment preparation](docs/azure-deployment.md) for environment configuration, TLS, pricing, OIDC, what-if and diagnostics.
