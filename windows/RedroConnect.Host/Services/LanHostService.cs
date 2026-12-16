using System.IO;
using System.Diagnostics;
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
    private readonly PairingCodeService _pairingCodes;
    private readonly IPAddress? _bindAddress;
    private readonly int _port;
    private readonly Func<CancellationToken, Task<byte[]>>? _frameProvider;
    private readonly SessionApprovalService _approvals;
    private readonly RemoteInputService _remoteInput;
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<ApprovalDecision>> _decisions = new();
    private readonly ConcurrentDictionary<long, TcpClient> _clients = new();
    private readonly ConcurrentDictionary<long, Task> _connectionTasks = new();
    private readonly SemaphoreSlim _connections = new(8, 8);
    private long _nextConnectionId;
    private TcpListener? _listener;
    private CancellationTokenSource? _shutdown;
    private X509Certificate2? _certificate;
    private Task? _acceptLoop;

    public event Action<SessionRequest>? RequestReceived;
    public event Action<string>? StatusChanged;

    public bool IsRunning => _listener is not null;
    public string Endpoint { get; private set; } = string.Empty;
    public string CertificateFingerprint { get; private set; } = string.Empty;

    public LanHostService(PairingCodeService pairingCodes, SessionApprovalService approvals, IPAddress? bindAddress = null, int port = Port, Func<CancellationToken, Task<byte[]>>? frameProvider = null)
    {
        if (port is < 0 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        _pairingCodes = pairingCodes;
        _approvals = approvals;
        _remoteInput = new RemoteInputService(() => _approvals.ActiveSession is { Permission: SessionPermission.RemoteControl, State: SessionState.Active });
        _bindAddress = bindAddress;
        _port = port;
        _frameProvider = frameProvider;
    }

    public void Start()
    {
        if (IsRunning)
            return;

        var address = _bindAddress ?? FindLanAddress();
        _certificate = LoadOrCreateCertificate();
        CertificateFingerprint = Convert.ToHexString(SHA256.HashData(_certificate.RawData));
        var listener = new TcpListener(address, _port);
        try
        {
            listener.Start(8);
            _listener = listener;
            _shutdown = new CancellationTokenSource();
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            Endpoint = $"{address}:{endpoint.Port}";
            _acceptLoop = AcceptLoopAsync(_shutdown.Token);
        }
        catch
        {
            listener.Stop();
            _certificate.Dispose();
            _certificate = null;
            CertificateFingerprint = string.Empty;
            throw;
        }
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

        foreach (var client in _clients.Values)
        {
            try
            {
                client.Dispose();
            }
            catch
            {
            }
        }

        var connectionTasks = _connectionTasks.Values.ToArray();
        if (connectionTasks.Length > 0)
        {
            try
            {
                await Task.WhenAll(connectionTasks).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        _clients.Clear();
        _connectionTasks.Clear();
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

    public void EndActiveSession()
    {
        _approvals.EndActiveSession();
        StatusChanged?.Invoke("Active remote session ended by the host.");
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

            var connectionId = Interlocked.Increment(ref _nextConnectionId);
            _clients[connectionId] = client;
            var connectionTask = Task.Run(() => HandleConnectionAsync(client, cancellationToken));
            _connectionTasks[connectionId] = connectionTask;
            _ = connectionTask.ContinueWith(
                completedTask =>
                {
                    _clients.TryRemove(connectionId, out var removedClient);
                    _connectionTasks.TryRemove(connectionId, out var removedTask);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }

    private async Task HandleConnectionAsync(TcpClient client, CancellationToken cancellationToken)
    {
        var connectionSlotAcquired = false;
        try
        {
            connectionSlotAcquired = await _connections.WaitAsync(0, cancellationToken).ConfigureAwait(false);
            if (!connectionSlotAcquired)
            {
                client.Dispose();
                return;
            }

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

                var payload = await LanProtocolCodec.ReadFrameAsync(tls, handshakeTimeout.Token).ConfigureAwait(false);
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
                    await LanProtocolCodec.WriteFrameAsync(tls, new PairResponseMessage("rejected", "invalid_request"), cancellationToken).ConfigureAwait(false);
                    return;
                }

                var pairingResult = _pairingCodes.TryConsumeCode(request.PairingCode);
                if (pairingResult != PairingCodeResult.Accepted)
                {
                    await LanProtocolCodec.WriteFrameAsync(tls, new PairResponseMessage("rejected", "pairing_code_rejected"), cancellationToken).ConfigureAwait(false);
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
                    await LanProtocolCodec.WriteFrameAsync(tls, new PairResponseMessage("rejected", "host_busy"), cancellationToken).ConfigureAwait(false);
                    return;
                }

                var decision = new TaskCompletionSource<ApprovalDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
                _decisions[requestId] = decision;
                RequestReceived?.Invoke(sessionRequest);

                var approvalGranted = false;
                try
                {
                    var selected = await decision.Task.WaitAsync(TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
                    if (selected.Approved)
                    {
                        approvalGranted = true;
                        await LanProtocolCodec.WriteFrameAsync(tls, new PairResponseMessage("approved", selected.Permission.ToString()), cancellationToken).ConfigureAwait(false);
                        StatusChanged?.Invoke("Approved viewer connected. Streaming the desktop.");
                        await RunApprovedSessionAsync(tls, selected.Permission, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await LanProtocolCodec.WriteFrameAsync(tls, new PairResponseMessage("rejected", "host_rejected"), cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (TimeoutException)
                {
                    _approvals.Reject(requestId);
                    await LanProtocolCodec.WriteFrameAsync(tls, new PairResponseMessage("rejected", "approval_timeout"), cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _decisions.TryRemove(requestId, out _);
                    if (approvalGranted)
                    {
                        _approvals.EndActiveSession();
                        StatusChanged?.Invoke("Remote session ended.");
                    }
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
        catch (Exception exception)
        {
            StatusChanged?.Invoke($"Screen streaming stopped: {exception.GetType().Name}");
        }
        finally
        {
            if (connectionSlotAcquired)
                _connections.Release();
        }
    }

    private async Task RunApprovedSessionAsync(Stream stream, SessionPermission permission, CancellationToken cancellationToken)
    {
        using var sessionShutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var inputTask = permission == SessionPermission.RemoteControl
            ? ProcessRemoteInputAsync(stream, sessionShutdown.Token)
            : Task.CompletedTask;

        try
        {
            while (!sessionShutdown.IsCancellationRequested)
            {
                var active = _approvals.ActiveSession;
                if (active is null)
                    return;
                if (active.State == SessionState.Paused)
                {
                    await Task.Delay(200, sessionShutdown.Token).ConfigureAwait(false);
                    continue;
                }
                if (_frameProvider is null)
                {
                    await Task.Delay(500, sessionShutdown.Token).ConfigureAwait(false);
                    continue;
                }
                var frameTimer = Stopwatch.StartNew();
                var frame = await _frameProvider(sessionShutdown.Token).ConfigureAwait(false);
                await LanProtocolCodec.WriteBinaryFrameAsync(stream, frame, sessionShutdown.Token).ConfigureAwait(false);
                frameTimer.Stop();
                var delay = FramePacingPolicy.GetDelay(frameTimer.Elapsed, frame.Length);
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, sessionShutdown.Token).ConfigureAwait(false);
            }
        }
        finally
        {
            sessionShutdown.Cancel();
            _remoteInput.ReleaseAll();
            try
            {
                await inputTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
            }
        }
    }

    private async Task ProcessRemoteInputAsync(Stream stream, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var payload = await LanProtocolCodec.ReadFrameAsync(stream, cancellationToken).ConfigureAwait(false);
            var message = JsonSerializer.Deserialize<RemoteInputMessage>(payload);
            if (message is null || string.IsNullOrWhiteSpace(message.Type))
                throw new InvalidDataException("Invalid remote input message.");

            switch (message.Type)
            {
                case "pointer":
                    if (message.X is not int x || message.Y is not int y || x is < 0 or > 65535 || y is < 0 or > 65535)
                        throw new InvalidDataException("Invalid pointer coordinates.");
                    _remoteInput.MovePointer(x, y);
                    break;
                case "button":
                    if (!Enum.TryParse<RemoteMouseButton>(message.Button, true, out var button) || message.Pressed is not bool pressed)
                        throw new InvalidDataException("Invalid mouse button message.");
                    _remoteInput.SetMouseButton(button, pressed);
                    break;
                case "scroll":
                    if (message.Delta is not int delta || delta is < -1200 or > 1200)
                        throw new InvalidDataException("Invalid scroll message.");
                    _remoteInput.Scroll(delta);
                    break;
                case "key":
                    if (message.Key is not ushort key || message.Pressed is not bool keyPressed)
                        throw new InvalidDataException("Invalid keyboard message.");
                    _remoteInput.SetKey(key, keyPressed);
                    break;
                case "text":
                    if (message.Text is null || message.Text.Length > 512)
                        throw new InvalidDataException("Invalid text input message.");
                    _remoteInput.TypeText(message.Text);
                    break;
                default:
                    throw new InvalidDataException("Unsupported remote input message.");
            }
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
    private sealed record RemoteInputMessage(string Type, int? X = null, int? Y = null, string? Button = null, bool? Pressed = null, int? Delta = null, ushort? Key = null, string? Text = null);
    private sealed record ApprovalDecision(bool Approved, SessionPermission Permission);
}
