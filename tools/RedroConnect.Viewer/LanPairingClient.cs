using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RedroConnect.Host.Services;

namespace RedroConnect.Viewer;

public sealed record LanPairingResponse(string Status, string Detail);

public static class LanPairingClient
{
    public static async Task<LanPairingResponse> PairAsync(
        string host,
        int port,
        string expectedFingerprint,
        string deviceName,
        string pairingCode,
        string requestedPermission,
        CancellationToken cancellationToken = default)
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
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        await using var network = client.GetStream();
        using var tls = new SslStream(network, false, (_, certificate, _, _) =>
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

        await LanProtocolCodec.WriteFrameAsync(tls, new PairRequest(
            "pair",
            1,
            deviceName.Trim(),
            Guid.NewGuid().ToString("N"),
            requestedPermission,
            pairingCode.Trim()), cancellationToken).ConfigureAwait(false);

        var payload = await LanProtocolCodec.ReadFrameAsync(tls, cancellationToken).ConfigureAwait(false);
        var response = System.Text.Json.JsonSerializer.Deserialize<PairResponse>(payload);
        if (response is null || string.IsNullOrWhiteSpace(response.Status) || string.IsNullOrWhiteSpace(response.Detail))
            throw new InvalidDataException("The host returned an invalid pairing response.");

        return new LanPairingResponse(response.Status, response.Detail);
    }

    private sealed record PairRequest(
        string Type,
        int ProtocolVersion,
        string DeviceName,
        string DeviceId,
        string RequestedPermission,
        string PairingCode);

    private sealed record PairResponse(string Status, string Detail);
}
