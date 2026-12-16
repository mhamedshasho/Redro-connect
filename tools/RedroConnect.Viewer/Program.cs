using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using RedroConnect.Host.Services;

if (args.Length < 2)
{
    Console.WriteLine("Usage: RedroConnect.Viewer <host-ip> <sha256-certificate-fingerprint> [port]");
    return 2;
}

var host = args[0];
var fingerprint = NormalizeFingerprint(args[1]);
var port = args.Length > 2 && int.TryParse(args[2], out var suppliedPort) ? suppliedPort : 47652;

if (fingerprint.Length != 64 || !fingerprint.All(Uri.IsHexDigit) || port is < 1 or > 65535)
{
    Console.Error.WriteLine("Invalid certificate fingerprint or port.");
    return 2;
}

Console.Write("Device name: ");
var deviceName = Console.ReadLine()?.Trim();
if (string.IsNullOrWhiteSpace(deviceName) || deviceName.Length > 80)
{
    Console.Error.WriteLine("Device name must contain 1 to 80 characters.");
    return 2;
}

Console.Write("Pairing code: ");
var pairingCode = Console.ReadLine()?.Trim();
if (string.IsNullOrWhiteSpace(pairingCode) || pairingCode.Length > 32)
{
    Console.Error.WriteLine("Invalid pairing code input.");
    return 2;
}

Console.Write("Permission (view/control): ");
var permissionInput = Console.ReadLine()?.Trim();
var permission = permissionInput?.Equals("control", StringComparison.OrdinalIgnoreCase) == true
    ? "RemoteControl"
    : permissionInput?.Equals("view", StringComparison.OrdinalIgnoreCase) == true
        ? "ViewOnly"
        : null;

if (permission is null)
{
    Console.Error.WriteLine("Permission must be view or control.");
    return 2;
}

var expectedFingerprint = Convert.FromHexString(fingerprint);
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
using var client = new TcpClient();

try
{
    await client.ConnectAsync(host, port, cancellation.Token);
    await using var network = client.GetStream();
    using var tls = new SslStream(network, false, (_, certificate, _, _) =>
    {
        if (certificate is null)
            return false;

        var actual = SHA256.HashData(certificate.GetRawCertData());
        return CryptographicOperations.FixedTimeEquals(actual, expectedFingerprint);
    });

    await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
    {
        TargetHost = "redro-connect.local",
        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        CertificateRevocationCheckMode = X509RevocationMode.NoCheck
    }, cancellation.Token);

    await LanProtocolCodec.WriteFrameAsync(tls, new PairRequest(
        "pair",
        1,
        deviceName,
        Guid.NewGuid().ToString("N"),
        permission,
        pairingCode), cancellation.Token);

    var payload = await LanProtocolCodec.ReadFrameAsync(tls, cancellation.Token);
    var response = JsonSerializer.Deserialize<PairResponse>(payload);

    if (response is null)
    {
        Console.Error.WriteLine("The host returned an invalid response.");
        return 1;
    }

    Console.WriteLine($"Host response: {response.Status}");
    Console.WriteLine($"Details: {response.Detail}");

    return response.Status == "approved" ? 0 : 1;
}
catch (AuthenticationException)
{
    Console.Error.WriteLine("TLS authentication failed. Verify the host fingerprint.");
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("The connection or host approval timed out.");
    return 1;
}
catch (SocketException exception)
{
    Console.Error.WriteLine($"LAN connection failed: {exception.Message}");
    return 1;
}
catch (IOException exception)
{
    Console.Error.WriteLine($"The host connection ended unexpectedly: {exception.Message}");
    return 1;
}

static string NormalizeFingerprint(string value) =>
    new string(value.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();

sealed record PairRequest(
    string Type,
    int ProtocolVersion,
    string DeviceName,
    string DeviceId,
    string RequestedPermission,
    string PairingCode);

sealed record PairResponse(string Status, string Detail);
