using System.IO;
using System.Net.Sockets;
using System.Security.Authentication;
using RedroConnect.Viewer;

if (args.Length < 2)
{
    Console.WriteLine("Usage: RedroConnect.Viewer <host-ip> <sha256-certificate-fingerprint> [port]");
    return 2;
}

var host = args[0];
var fingerprint = args[1];
var port = args.Length > 2 && int.TryParse(args[2], out var suppliedPort) ? suppliedPort : 47652;

if (port is < 1 or > 65535)
{
    Console.Error.WriteLine("Invalid port.");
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

using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));

try
{
    var response = await LanPairingClient.PairAsync(
        host,
        port,
        fingerprint,
        deviceName,
        pairingCode,
        permission,
        cancellation.Token);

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
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}
