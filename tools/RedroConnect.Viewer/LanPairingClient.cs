using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RedroConnect.Host.Services;

namespace RedroConnect.Viewer;

public sealed record LanPairingResponse(string Status, string Detail);

public sealed class LanViewerConnection : IAsyncDisposable
{
    private readonly TcpClient? _client;
    private readonly SslStream? _tls;

    internal LanViewerConnection(LanPairingResponse response, TcpClient? client, SslStream? tls)
    {
        Response = response;
        _client = client;
        _tls = tls;
    }

    public LanPairingResponse Response { get; }

    public Task<byte[]> ReadNextFrameAsync(CancellationToken cancellationToken = default)
    {
        if (_tls is null)
            throw new InvalidOperationException("The host did not approve this connection.");
        return LanProtocolCodec.ReadBinaryFrameAsync(_tls, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_tls is not null)
            await _tls.DisposeAsync().ConfigureAwait(false);
        _client?.Dispose();
    }
}

public static class LanPairingClient
{
    public static async Task<LanPairingResponse> PairAsync(string host, int port, string expectedFingerprint, string deviceName, string pairingCode, string requestedPermission, CancellationToken cancellationToken = default)
    {
        await using var connection = await ConnectAsync(host, port, expectedFingerprint, deviceName, pairingCode, requestedPermission, cancellationToken).ConfigureAwait(false);
        return connection.Response;
    }

    public static async Task<LanViewerConnection> ConnectAsync(string host, int port, string expectedFingerprint, string deviceName, string pairingCode, string requestedPermission, CancellationToken cancellationToken = default)
    {
        var normalizedFingerprint = new string(expectedFingerprint.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (normalizedFingerprint.Length != 64)
            throw new ArgumentException("A SHA-256 certificate fingerprint is required.", nameof(expectedFingerprint));
        if (string.IsNullOrWhiteSpace(deviceName) || deviceName.Trim().Length > 80)
            throw new ArgumentException("Device name must contain 1 to 80 characters.", nameof(deviceName));
        if (string.IsNullOrWhiteSpace(pairingCode) || pairingCode.Length > 32)
            throw new ArgumentException("Pairing code is invalid.", nameof(pairingCode));
        if (requestedPermission is not ("ViewOnly" or "RemoteControl"))
            throw new ArgumentException("Requested permission is invalid.", nameof(requestedPermission));

        var expectedBytes = Convert.FromHexString(normalizedFingerprint);
        var client = new TcpClient();
        SslStream? tls = null;
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            tls = new SslStream(client.GetStream(), false, (_, certificate, _, _) =>
            {
                if (certificate is null)
                    return false;
                var actual = SHA256.HashData(certificate.GetRawCertData());
                return CryptographicOperations.FixedTimeEquals(actual, expectedBytes);
            });
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = "redro-connect.local",
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck
            }, cancellationToken).ConfigureAwait(false);
            await LanProtocolCodec.WriteFrameAsync(tls, new PairRequest("pair", 1, deviceName.Trim(), Guid.NewGuid().ToString("N"), requestedPermission, pairingCode.Trim()), cancellationToken).ConfigureAwait(false);
            var payload = await LanProtocolCodec.ReadFrameAsync(tls, cancellationToken).ConfigureAwait(false);
            var response = System.Text.Json.JsonSerializer.Deserialize<PairResponse>(payload);
            if (response is null || string.IsNullOrWhiteSpace(response.Status) || string.IsNullOrWhiteSpace(response.Detail))
                throw new InvalidDataException("The host returned an invalid pairing response.");
            if (response.Status != "approved")
            {
                await tls.DisposeAsync().ConfigureAwait(false);
                client.Dispose();
                return new LanViewerConnection(new LanPairingResponse(response.Status, response.Detail), null, null);
            }
            return new LanViewerConnection(new LanPairingResponse(response.Status, response.Detail), client, tls);
        }
        catch
        {
            if (tls is not null)
                await tls.DisposeAsync().ConfigureAwait(false);
            client.Dispose();
            throw;
        }
    }

    private sealed record PairRequest(string Type, int ProtocolVersion, string DeviceName, string DeviceId, string RequestedPermission, string PairingCode);
    private sealed record PairResponse(string Status, string Detail);
}
