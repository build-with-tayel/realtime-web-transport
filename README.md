# Realtime WebTransport

An educational order tracker exploring WebTransport over HTTP/3 and a separately identified WebSocket fallback for mobile clients.

WebTransport is a modern client-server transport API and protocol that primarily uses HTTP/3 over QUIC. It supports multiple independent reliable streams and unreliable datagrams within a session. An HTTP/2 mapping is also being developed, with different transport guarantees. [WebTransport API](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport_API) · [HTTP/2 specification draft](https://datatracker.ietf.org/doc/draft-ietf-webtrans-http2/)

## Real-time series

Follow the same order-tracking demo across eight techniques.

- [01 · Short polling](https://github.com/build-with-tayel/realtime-short-polling/blob/dev/README.md)
- [02 · Long polling](https://github.com/build-with-tayel/realtime-long-polling/blob/dev/README.md)
- [03 · Server-Sent Events](https://github.com/build-with-tayel/realtime-sse/blob/dev/README.md)
- [04 · WebSockets](https://github.com/build-with-tayel/realtime-websockets/blob/dev/README.md)
- [05 · SignalR](https://github.com/build-with-tayel/realtime-signalr/blob/dev/README.md)
- [06 · Azure Web PubSub](https://github.com/build-with-tayel/realtime-managed-pubsub/blob/dev/README.md)
- [07 · gRPC streaming](https://github.com/build-with-tayel/realtime-gRPC/blob/dev/README.md)
- **08 · WebTransport (current)**

## Architecture

WebTransport provides long-lived sessions over HTTP/3, which runs on QUIC with encrypted UDP transport. A session can carry independent reliable streams in either direction and can also support unreliable datagrams. The browser demo exercises reliable streams, while the native Expo app uses a persistent WebSocket over TCP.

```mermaid
flowchart LR
    subgraph Clients
        Browser["Chrome browser companion"]
        Mobile["Expo mobile"]
        Swagger["Swagger UI"]
    end
    subgraph API["ASP.NET Core API"]
        WT["WebTransport endpoint"]
        WS["WebSocket fallback"]
        REST["REST order helpers"]
        Stream["Order stream service"]
        Store["In-memory order store"]
        Registry["Per-order subscriber registry"]
        Metrics["Transport-tagged metrics"]
    end
    Browser <-->|"HTTP/3 - QUIC + TLS"| WT
    Mobile <-->|"WS(S) - TCP"| WS
    Mobile -->|"POST /orders"| REST
    Swagger -->|"Create, get, advance"| REST
    REST --> Store
    Store -->|"Publish versioned snapshots"| Registry
    WT <-->|"Subscribe and status"| Stream
    WS <-->|"Subscribe and status"| Stream
    Stream -->|"Read current snapshot"| Store
    Registry -->|"Targeted updates"| Stream
    Registry --> Metrics
    Stream --> Metrics
```

The registry maintains one bounded snapshot queue per subscriber. Registering before reading the initial snapshot protects against an advance occurring during subscription. The stream service skips versions already seen, sends the delivered snapshot and disposes the subscription.

See [WebTransport API](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport_API) and [QUIC (RFC 9000)](https://www.rfc-editor.org/rfc/rfc9000.html).

## Capability spike

Verified on December 26, 2026, using macOS 26.2 on arm64, .NET SDK 11.0.101, ASP.NET Core 11.0.1, MsQuic 2.6.5, Chrome 159.0.8154.113, pinned Chromium 161.0.8219.4 and Expo SDK 58 / React Native 0.88.2 on an iPhone 17 Pro simulator.

| Capability | Evidence | Result |
| --- | --- | --- |
| .NET QUIC | `QuicListener.IsSupported`, `QuicConnection.IsSupported` | Both returned true with MsQuic installed and its library path configured. |
| HTTP/3 and TLS | Exact HTTP/3 .NET client request to `/transport` | HTTP/3.0, HTTPS true. |
| Kestrel WebTransport | Experimental feature switch, Chrome WebTransport API, server-initiated stream | Chrome received `webtransport-ok`; backend reported HTTP/3 and WebTransport true. The complete order smoke also passed in pinned Chromium. |
| Expo Go | Native JavaScript capability probe on iOS | `WebTransport: undefined`, `WebSocket: function`, `Fetch: function`. |
| Linux CI | MsQuic installation, exact HTTP/3 probe and pinned Chromium smoke | Native WebTransport job passed on the [infrastructure PR](https://github.com/build-with-tayel/realtime-web-transport/actions/runs/51997604170/job/160770007450). |
| Azure App Service | Documented HTTP/2 configuration and frontend architecture, compiled Bicep and local hosted-profile smoke | Native WebTransport ingress remains unverified. App Service is the modeled WebSocket fallback host; live deployment remains deferred. |

Kestrel's WebTransport API is experimental and has known compatibility limitations with some standards-based clients. The Chrome spike proves one server-initiated unidirectional stream on a local HTTP/3 session. The order demo also verifies a client-initiated bidirectional subscribe stream and server-initiated status stream. Datagram delivery, other clients, native Expo libraries and live Azure hosting require additional verification.

### Local transport decision

- **WebTransport:** browser demo over HTTP/3, using the experimental Kestrel feature. The endpoint is enabled in Development with QUIC available.
- **WebSocket fallback:** native Expo order tracking through the `/ws-fallback` endpoint, with independent connection labels and diagnostics. The Expo app displays a capability badge and live progress.
- **Azure:** plan the fallback hosting path. Native WebTransport requires a separately validated hosting path with end-to-end UDP/QUIC support. Cloud deployment remains deferred.

Both endpoints consume the same order snapshots and message contract. See [ADR 001](docs/adr-001-use-webtransport-and-websocket-fallback.md).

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

### Lifecycle

```mermaid
sequenceDiagram
    participant Expo as Expo mobile
    participant REST as REST API
    participant Swagger as Swagger UI
    participant Store as Order store
    participant Registry as Subscription registry
    participant WT as WebTransport browser
    Expo->>REST: POST /orders
    REST->>Store: Create order
    REST-->>Expo: Placed v0
    Expo->>Registry: WebSocket fallback subscribe
    Registry-->>Expo: Status Placed v0
    WT->>Registry: HTTP/3 session + bidirectional subscribe
    Registry-->>WT: Unidirectional status stream, Placed v0
    Note over WT,Registry: Ping on subscribe stream every 5 seconds
    loop Advance three times
        Swagger->>REST: POST /orders/id/advance
        REST->>Store: Advance order
        Store->>Registry: Publish newer version
        Registry-->>WT: Status JSON line
        Registry-->>Expo: Status JSON message
    end
    Registry-->>WT: Delivered v3 and stream FIN
    Registry-->>Expo: Delivered v3 and normal close
    Note over Registry: Both subscriptions released
```

Swagger UI is available in Development and Staging at `http://localhost:5069/swagger/index.html` (OpenAPI JSON at `/openapi/v1.json`).

1. Start the backend with MsQuic available. Open [Swagger UI](http://localhost:5069/swagger/index.html) and [the browser demo](http://localhost:5069/webtransport-demo) in Chrome.
2. Start the Expo app using the commands below. Tap **Create order** and copy the ID from its progress card. Alternatively, create an order in Swagger for a browser-only demonstration.
3. Enter that same order ID in the browser companion and select **Connect**. The companion fetches its local certificate fingerprint, establishes the WebTransport session and displays the initial Placed snapshot. Expo displays Connected with its WebSocket fallback badge.
4. In Swagger, execute `POST /orders/{id}/advance` three times, using the returned ID each time. Both active clients display Placed, Preparing, OnTheWay and Delivered with versions 0–3.
5. Confirm Completed in the browser and Expo, and a subscriber count of zero in the backend logs. The browser closes its WebTransport session and the mobile app closes its WebSocket.

A terminal can also subscribe to the same order instead of, or alongside, Expo:

```sh
node scripts/watch-fallback.mjs ORD-0001
```

Replace `ORD-0001` with the actual ID. For a deployed HTTPS API, set `WS_FALLBACK_URL=wss://<host>/ws-fallback`. The fallback remains available without QUIC.

### Stream experiment

The browser opens a **bidirectional** stream to send its subscription and heartbeat messages. The server opens a **unidirectional** stream to send versioned order snapshots. This experiment verifies real HTTP/3 WebTransport stream creation and delivery.

Reliable streams carry ordered bytes within each stream. Bidirectional streams allow reads and writes; unidirectional streams have a single sending direction. The app puts one complete JSON message on each newline, because a stream read can split or combine messages.

Datagrams are an alternative for transient information such as live game positions or sensor samples where the newest value can replace a lost packet. QUIC datagrams have no transport-level retransmission and may arrive out of order. The order tracker uses reliable snapshots. See [QUIC datagrams (RFC 9221)](https://www.rfc-editor.org/rfc/rfc9221.html).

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

## Trade-offs and comparison

### Pros

| Advantage | What it means |
|---|---|
| Independent streams | QUIC avoids TCP-style head-of-line blocking across streams. Loss delays streams whose data needs retransmission, while unrelated streams can continue, subject to shared congestion and flow control. |
| Unreliable datagrams | QUIC datagrams carry time-sensitive messages without transport-level retransmission. Game positions, telemetry and selected media updates can tolerate loss when newer data supersedes older data. |
| Fast connection setup and mobility | QUIC integrates TLS with its transport handshake and supports session resumption. Connection IDs enable migration between network paths when supported, such as switching from Wi-Fi to cellular. |
| Simpler client-to-server setup than WebRTC | For direct communication with a known server, WebTransport avoids requiring the WebRTC offer/answer and ICE/STUN/TURN workflow. Applications can define their own data formats and media handling. |
| Modern browser availability | The WebTransport API reached Baseline in March 2026, with support across current major browsers. Older versions, native mobile runtimes and individual API features still require compatibility checks. |

See [QUIC transport (RFC 9000)](https://www.rfc-editor.org/rfc/rfc9000.html), [QUIC datagrams (RFC 9221)](https://www.rfc-editor.org/rfc/rfc9221.html) and [MDN WebTransport API](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport_API).

### Cons

| Disadvantage | What it means |
|---|---|
| Server and infrastructure compatibility | QUIC and WebTransport support varies across backend runtimes, reverse proxies, CDNs and cloud ingress. HTTP/3 support alone does not establish WebTransport session support. |
| UDP restrictions and fallback behavior | Restrictive networks can block or throttle UDP. Applications need an explicit compatibility strategy. HTTP/2 WebTransport is under development and uses reliable TCP delivery, so it cannot provide QUIC's loss-independent streams or unreliable network delivery. WebSocket fallback also uses reliable messages. |
| Application complexity | Applications manage stream lifecycle, framing, backpressure, ordering across streams and recovery. Datagram users must decide how to handle loss, duplication, stale messages and any application-level retries. |
| CPU and observability trade-offs | QUIC's encryption and transport processing can increase CPU demand depending on implementation and workload. Encrypted transport metadata limits traditional passive network inspection, making endpoint telemetry important. |
| Older clients and interoperability | Legacy browsers, mobile runtimes and experimental server libraries may require fallback. Protocol versions, certificate handling, UDP reachability and actual client-server interoperability need validation. |

See [WebTransport over HTTP/2 draft](https://datatracker.ietf.org/doc/draft-ietf-webtrans-http2/), [QUIC applicability (RFC 9308)](https://www.rfc-editor.org/rfc/rfc9308.html) and [streaming media operational considerations (RFC 9317)](https://www.rfc-editor.org/rfc/rfc9317.html).

### WebTransport vs. WebSocket

| Aspect | Browser WebTransport | Expo WebSocket fallback |
| --- | --- | --- |
| Underlying transport | HTTP/3 over QUIC/UDP with TLS | WebSocket upgrade over TCP; WSS uses TLS |
| Application primitives | One client bidirectional subscribe stream and one server unidirectional status stream per order | One bidirectional message socket per order |
| Delivery | Reliable, ordered bytes within each stream | Reliable, ordered messages on the socket |
| Multiplexing | Independent QUIC streams can share a connection; this demo uses two streams per session | Application-defined multiplexing on a socket; this demo uses one per order |
| Framing | UTF-8 JSON lines, parsed across chunks | One UTF-8 JSON message per WebSocket message |
| Datagram support | Protocol supports unreliable datagrams; the installed server API leaves application datagram access deferred | Reliable messages |
| Idle traffic in this demo | Application heartbeat every 5 seconds, 15-second idle cleanup | Protocol keepalive configured for 30 seconds, 15-second pong timeout |
| Snapshot delivery | Initial snapshot plus three updates for a complete order | The same four versioned snapshots |
| Browser / mobile reach | Verified Chrome 159, Chromium 161 and Linux CI | Verified Expo SDK 58 iOS simulator and Node.js fallback watcher |
| Hosting | Local experimental Kestrel, working MsQuic, UDP/QUIC and certificate pinning | App Service HTTPS/WSS hosting model, locally validated |
| Reconnection | Browser reconnects manually to obtain the current snapshot | Bounded exponential retry, latest snapshot on resubscribe |

QUIC's independent streams can reduce head-of-line blocking between streams when packet loss occurs. Congestion and flow control still affect the shared connection, and each reliable stream preserves byte ordering. The local smoke tests established functional delivery and protocol negotiation. Quantitative latency, throughput and packet-loss comparisons require controlled benchmarks. See [QUIC transport (RFC 9000)](https://www.rfc-editor.org/rfc/rfc9000.html) and [QUIC applicability (RFC 9308)](https://www.rfc-editor.org/rfc/rfc9308.html).

### How this demo handles transport and recovery

- **Latency and concurrency:** HTTP/3 gives independent streams and opportunities for efficient transport multiplexing. This simple order feed uses a single subscription per order and therefore has limited opportunity to benefit from multiple concurrent streams.
- **Delivery semantics:** Reliable streams are appropriate for these state updates. Versioned current snapshots support recovery after disconnects, while full event replay would require durable storage.
- **Resource usage:** Each active subscription owns a bounded queue of up to 64 snapshots. The one-instance in-memory architecture needs shared storage and distributed fan-out before horizontal scaling.
- **Client compatibility:** The experimental Kestrel implementation and browser API require compatible versions, QUIC support and certificate handling. Expo Go's runtime capability probe supports the WebSocket fallback.
- **Hosting and cost:** Azure App Service has a prepared single-worker fallback configuration. The estimated Linux B1 hosting cost is $12.41/month per environment before telemetry and traffic charges ([cost estimate](docs/azure-deployment.md#estimated-monthly-cost)). Native WebTransport hosting requires a separately verified QUIC-capable ingress path; its cost has not been estimated.
- **Operational complexity:** The local native transport needs MsQuic, TLS, UDP reachability and session/stream diagnostics. The fallback uses the platform-managed HTTPS/WSS certificate and established WebSocket infrastructure.

### When to use WebTransport

- Low-latency multiplayer games that mix reliable commands with disposable position updates.
- Custom live media or AI streaming workloads that need independent control, data or media streams and can tolerate loss for selected messages.
- Multiplexed real-time communication where independent stream progress and QUIC connection mobility are valuable.

For standard CRUD, REST/JSON remains a straightforward choice. [WebSockets](https://github.com/build-with-tayel/realtime-websockets/blob/dev/README.md) fit chat and general bidirectional messaging, while [SSE](https://github.com/build-with-tayel/realtime-sse/blob/dev/README.md) fits one-way browser feeds.

This order tracker demonstrates reliable WebTransport streams in the browser and uses the WebSocket fallback for native Expo clients. Application-level datagram delivery and live native WebTransport cloud hosting remain deferred.

## Final verification

The final local verification passed:

- 29 xUnit tests, Release build and publish, formatting and both capability-probe builds.
- Exact HTTP/3 diagnostic and pinned Chromium WebTransport smoke, plus two-order WebSocket fallback smoke in Development, Staging and Production.
- Real Swagger-driven order delivery across Chrome and the native iPhone 17 simulator at the same time. A second order remained at version 0. Backend subscriber counts returned to zero.
- TypeScript, Expo lint, Expo Doctor (20/20), iOS and Android bundle exports.
- Both Mermaid diagrams, all Bicep environment templates and workflow validation.
- NuGet and browser-test package audits with zero findings. Expo's dependency tree reports three moderate advisories.

All six checks on [infrastructure PR #3](https://github.com/build-with-tayel/realtime-web-transport/pull/3) passed, including the Linux-native HTTP/3 browser job. Azure deployment remains disabled pending an authorized, authenticated subscription and live hosting verification.

## Video recording

Recording link: To be added after recording.

Suggested demonstration:

1. Show the two local listeners, successful exact HTTP/3 probe and transport capability response.
2. Run the Expo app and create an order. Show its WebSocket fallback badge.
3. Open the Chrome WebTransport companion, enter the same order ID and connect.
4. Advance the order three times in Swagger, showing both clients receiving the same status and version updates.
5. Show the Delivered state, stream completion, normal WebSocket closure and zero subscribers.
6. Explain the bidirectional subscribe stream, unidirectional status stream, datagram API boundary and Azure fallback hosting decision.
