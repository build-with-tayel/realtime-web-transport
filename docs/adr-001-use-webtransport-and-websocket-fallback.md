# ADR 001 – Use WebTransport with a WebSocket fallback

**Status:** Accepted

## Context

The order tracker demonstrates HTTP/3 transport capabilities and needs live status updates on native Expo clients.

## Decision

Use experimental Kestrel WebTransport for the local browser demo, with a bidirectional subscription stream and a server-initiated unidirectional status stream. Native Expo uses the explicitly named `/ws-fallback` WebSocket endpoint. Both paths share order state, versioned messages and subscription cleanup.

## Consequences

WebTransport provides a real QUIC stream experiment. The tested Expo runtime has no WebTransport API, and Kestrel exposes no public application datagram API. Azure App Service infrastructure supports the fallback; native WebTransport hosting needs independent verification. The application uses the latest snapshot to recover from disconnections.
