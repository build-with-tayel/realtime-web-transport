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

Kestrel's WebTransport API is experimental and has known compatibility limitations with some standards-based clients. The working Chrome spike proves one server-initiated unidirectional stream on a local HTTP/3 session. Datagram support, other clients, native Expo libraries and live Azure hosting require additional verification.

### Local transport decision

- **WebTransport:** browser demo over HTTP/3, using the experimental Kestrel feature.
- **WebSocket fallback:** native Expo order tracking through the planned `/ws-fallback` endpoint, with independent connection labels and diagnostics.
- **Azure:** plan the fallback hosting path. Native WebTransport requires a separately validated hosting path with end-to-end UDP/QUIC support. Cloud deployment remains deferred.

The paths will consume the same order snapshots and message contract. Both transport endpoints and their subscriber registry are planned for the next backend tasks.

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
| `http://localhost:5069` | HTTP/1.1 REST helpers and future WebSocket fallback |
| `https://localhost:7069` | TLS with HTTP/1.1, HTTP/2 and HTTP/3 when QUIC is available |

When QUIC is available, Development generates an in-memory ECDSA certificate valid for ten days with a new SHA-256 fingerprint on each start. Use the printed fingerprint for exact certificate pinning. This also avoids the TLS handshake failure observed with the default RSA development certificate on the tested macOS/MsQuic setup. On systems without QUIC, Kestrel uses its ordinary HTTPS development certificate and TCP HTTP protocols.

### Verify the negotiated HTTP version

```sh
curl -fsS http://localhost:5069/transport
dotnet run --project spikes/Http3Probe -- \
  https://localhost:7069/transport '<Base64 SHA-256 fingerprint printed by the backend>'
```

Expected HTTP/3 output:

```json
{"protocol":"HTTP/3","isHttps":true,"quicSupported":true}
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

## Transport message contract

The planned transports share UTF-8 JSON messages with explicit discriminators. WebTransport streams will delimit messages with a newline; WebSocket will send one JSON message per text message.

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

Contract records are in [Contracts/Transport](apps/backend/Contracts/Transport). The status and version originate from the in-memory order store.

## Format and build

```sh
dotnet format apps/backend/OrderTracker.sln --verify-no-changes
dotnet build apps/backend/OrderTracker.sln
dotnet build spikes/WebTransportProbe
dotnet build spikes/Http3Probe
```
