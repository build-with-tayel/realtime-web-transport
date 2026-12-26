namespace OrderTracker.Contracts.Transport;

public sealed record TransportInfoResponse(string Protocol, bool IsHttps, bool QuicSupported, bool WebTransportEnabled);
