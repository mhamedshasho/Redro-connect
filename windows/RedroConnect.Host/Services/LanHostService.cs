using System.Buffers.Binary;
using System.IO;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using RedroConnect.Host.Models;

namespace RedroConnect.Host.Services;

public sealed class LanHostService : IAsyncDisposable
{
    private const int Port = 47652;
    private const int MaximumFrameLength = 16 * 1024;
    private readonly PairingCodeService _pairingCodes;
    private readonly SessionApprovalService _approvals;
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<ApprovalDecision>> _decisions = new();
    private readonly SemaphoreSlim _connections = new(8, 8);
    private TcpListener? _listener;
    private CancellationTokenSource? _shutdown;
    private X509Certificate2? _certificate;
    private Task? _acceptLoop;

    public event Action<SessionRequest>? RequestReceived;
    public event Action<string>? StatusChanged;

    public bool IsRunning => _listener is not null;
    public string Endpoint { get; private set; } = string.Empty;
    public string CertificateFingerprint { get; private set; } = string.Empty;

    public LanHostService(PairingCodeService pairingCodes, SessionApprovalService approvals)
    {
        _pairingCodes = pairingCodes;
        _approvals = approvals;
    }

    public void Start()
    {
        if (IsRunning)
            return;

        var address = FindLanAddress();
        _certificate = LoadOrCreateCertificate();
        CertificateFingerprint = Convert.ToHexString(SHA256.HashData(_certificate.RawData));
        _listener = new TcpListener(address, Port);
        _listener.Start(8);
        _shutdown = new CancellationTokenSource();
        Endpoint = $"{address}:{Port}";
        _acceptLoop = AcceptLoopAsync(_shutdown.Token);
        StatusChanged?.Invoke($"LAN hosting active at {Endpoint}");
    }

    public async Task StopAsync()
    {
        var listener = _listener;
        var shutdown = _shutdown;
        if (listener is null || shutdown is null)
            return;

        _listener = null;
        _shutdown = null;
        shutdown.Cancel();
        listener.Stop();

        foreach (var pending in _decisions.ToArray())
            pending.Value.TrySetResult(new ApprovalDecision(false, SessionPermission.ViewOnly));

        _pairingCodes.Revoke();
        _approvals.ClearPendingRequests();
        _approvals.EndActiveSession();

        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _certificate?.Dispose();
        _certificate = null;
        Endpoint = string.Empty;
        CertificateFingerprint = string.Empty;
        StatusChanged?.Invoke("LAN hosting stopped");
        shutdown.Dispose();
    }

    public void ResolveRequest(Guid requestId, bool approved, SessionPermission permission)
    {
        if (_decisions.TryGetValue(requestId, out var decision))
            decision.TrySetResult(new ApprovalDecision(approved, permission));
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        var listener = _listener!;
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            _ = HandleConnectionAsync(client, cancellationToken);
        }
    }

    private async Task HandleConnectionAsync(TcpClient client, CancellationToken cancellationToken)
    {
        if (!await _connections.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            client.Dispose();
            return;
        }

        try
        {
            using (client)
            using (var network = client.GetStream())
            using (var tls = new System.Net.Security.SslStream(network, false))
            using (var handshakeTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                handshakeTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                await tls.AuthenticateAsServerAsync(new System.Net.Security.SslServerAuthenticationOptions
                {
                    ServerCertificate = _certificate,
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    ClientCertificateRequired = false,
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck
                }, handshakeTimeout.Token).ConfigureAwait(false);

                var payload = await ReadFrameAsync(tls, handshakeTimeout.Token).ConfigureAwait(false);
                var request = JsonSerializer.Deserialize<PairRequestMessage>(payload);
                if (request is null ||
                    request.Type != "pair" ||
                    request.ProtocolVersion != 1 ||
                    string.IsNullOrWhiteSpace(request.DeviceName) ||
                    string.IsNullOrWhiteSpace(request.DeviceId) ||
                    !Enum.TryParse<SessionPermission>(request.RequestedPermission, true, out var permission) ||
                    request.DeviceName.Length > 80 ||
                    request.DeviceId.Length > 128 ||
                    string.IsNullOrWhiteSpace(request.PairingCode))
                {
                    await WriteFrameAsync(tls, new PairResponseMessage("rejected", "invalid_request"), cancellationToken).ConfigureAwait(false);
                    return;
                }

                var pairingResult = _pairingCodes.TryConsumeCode(request.PairingCode);
                if (pairingResult != PairingCodeResult.Accepted)
                {
                    await WriteFrameAsync(tls, new PairResponseMessage("rejected", "pairing_code_rejected"), cancellationToken).ConfigureAwait(false);
                    return;
                }

                var sessionRequest = new SessionRequest(
                    request.DeviceName,
                    request.DeviceId,
                    DateTimeOffset.UtcNow,
                    permission);

                var submitResult = _approvals.SubmitRequest(sessionRequest, out var requestId);
                if (submitResult != SessionApprovalResult.Accepted)
                {
                    await WriteFrameAsync(tls, new PairResponseMessage("rejected", "host_busy"), cancellationToken).ConfigureAwait(false);
                    return;
                }

                var decision = new TaskCompletionSource<ApprovalDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
                _decisions[requestId] = decision;
                RequestReceived?.Invoke(sessionRequest);

                try
                {
                    var selected = await decision.Task.WaitAsync(TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
                    if (selected.Approved)
                    {
                        await WriteFrameAsync(tls, new PairResponseMessage("approved", selected.Permission.ToString()), cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await WriteFrameAsync(tls, new PairResponseMessage("rejected", "host_rejected"), cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (TimeoutException)
                {
                    _approvals.Reject(requestId);
                    await WriteFrameAsync(tls, new PairResponseMessage("rejected", "approval_timeout"), cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _decisions.TryRemove(requestId, out _);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (AuthenticationException)
        {
        }
        catch (IOException)
        {
        }
        catch (SocketException)
        {
        }
        catch (JsonException)
        {
        }
        catch (InvalidDataException)
        {
        }
        finally
        {
            _connections.Release();
        }
    }

    private static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is <= 0 or > MaximumFrameLength)
            throw new InvalidDataException("Invalid protocol frame length.");

        var payload = new byte[length];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        return payload;
    }

    private static async Task WriteFrameAsync(Stream stream, PairResponseMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message);
        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (count == 0)
                throw new EndOfStreamException();
            offset += count;
        }
    }

    private static IPAddress FindLanAddress()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(x => x.OperationalStatus == OperationalStatus.Up &&
                                 x.NetworkInterfaceType != NetworkInterfaceType.Loopback))
        {
            var properties = adapter.GetIPProperties();
            if (!properties.GatewayAddresses.Any(x => x.Address.AddressFamily == AddressFamily.InterNetwork))
                continue;

            var address = properties.UnicastAddresses
                .Select(x => x.Address)
                .FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork &&
                                     !IPAddress.IsLoopback(x) &&
                                     !x.ToString().StartsWith("169.254.", StringComparison.Ordinal));
            if (address is not null)
                return address;
        }

        throw new InvalidOperationException("No active IPv4 LAN connection was found.");
    }

    private static X509Certificate2 LoadOrCreateCertificate()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        var existing = store.Certificates
            .Find(X509FindType.FindBySubjectName, "Redro Connect Host", false)
            .OfType<X509Certificate2>()
            .FirstOrDefault(x => x.HasPrivateKey && x.NotAfter > DateTime.UtcNow.AddDays(1));

        if (existing is not null)
            return new X509Certificate2(existing);

        using var rsa = RSA.Create(3072);
        var request = new CertificateRequest("CN=Redro Connect Host", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        var eku = new OidCollection { new("1.3.6.1.5.5.7.3.1") };
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(eku, true));
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(3));
        var persisted = new X509Certificate2(created.Export(X509ContentType.Pfx), (string?)null,
            X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.UserKeySet);
        store.Add(persisted);
        return new X509Certificate2(persisted);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }

    private sealed record PairRequestMessage(
        string Type,
        int ProtocolVersion,
        string DeviceName,
        string DeviceId,
        string RequestedPermission,
        string PairingCode);

    private sealed record PairResponseMessage(string Status, string Detail);
    private sealed record ApprovalDecision(bool Approved, SessionPermission Permission);
}
