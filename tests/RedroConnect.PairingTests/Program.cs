using System.Text.Json;
using System.Net;
using System.Security.Authentication;
using RedroConnect.Viewer;
using RedroConnect.Host.Models;
using RedroConnect.Host.Services;

var passed = 0;
Run("generated code uses supported length and alphabet", () =>
{
    var service = new PairingCodeService();
    var code = service.CreateCode();
    Assert(code.Length == 8, "default length");
    Assert(code.All(c => "23456789ABCDEFGHJKLMNPQRSTUVWXYZ".Contains(c)), "alphabet");
});
Run("valid code is accepted once", () =>
{
    var service = new PairingCodeService();
    var code = service.CreateCode();
    Assert(service.TryConsumeCode(code) == PairingCodeResult.Accepted, "first consume");
    Assert(service.TryConsumeCode(code) == PairingCodeResult.NoActiveCode, "second consume");
});
Run("input is normalized", () =>
{
    var service = new PairingCodeService();
    var code = service.CreateCode();
    Assert(service.TryConsumeCode("  " + code.ToLowerInvariant() + "  ") == PairingCodeResult.Accepted, "normalized input");
});
Run("fifth invalid attempt revokes the code", () =>
{
    var service = new PairingCodeService();
    var code = service.CreateCode();
    for (var i = 0; i < 4; i++)
        Assert(service.TryConsumeCode("INVALID!") == PairingCodeResult.Invalid, $"invalid attempt {i + 1}");
    Assert(service.TryConsumeCode("INVALID!") == PairingCodeResult.AttemptsExceeded, "fifth invalid attempt");
    Assert(service.TryConsumeCode(code) == PairingCodeResult.NoActiveCode, "code revoked");
});
Run("expired code is rejected", () =>
{
    var service = new PairingCodeService();
    var code = service.CreateCode(lifetime: TimeSpan.FromMilliseconds(30));
    Thread.Sleep(80);
    Assert(service.TryConsumeCode(code) == PairingCodeResult.Expired, "expired result");
});
Run("revoke clears active code", () =>
{
    var service = new PairingCodeService();
    var code = service.CreateCode();
    service.Revoke();
    Assert(service.TryConsumeCode(code) == PairingCodeResult.NoActiveCode, "revoked result");
});
Run("creating a new code invalidates the previous code", () =>
{
    var service = new PairingCodeService();
    var oldCode = service.CreateCode();
    var newCode = service.CreateCode();
    Assert(oldCode != newCode, "fresh random code");
    Assert(service.TryConsumeCode(oldCode) == PairingCodeResult.Invalid, "old code rejected");
    Assert(service.TryConsumeCode(newCode) == PairingCodeResult.Accepted, "new code accepted");
});
Run("concurrent consumers can accept a code only once", () =>
{
    var service = new PairingCodeService();
    var code = service.CreateCode();
    var results = new PairingCodeResult[32];
    Parallel.For(0, results.Length, i => results[i] = service.TryConsumeCode(code));
    Assert(results.Count(x => x == PairingCodeResult.Accepted) == 1, "exactly one accepted result");
    Assert(results.Count(x => x == PairingCodeResult.NoActiveCode) == 31, "remaining consumers rejected");
});
Run("session requests are validated and queued", () =>
{
    var service = new SessionApprovalService();
    var result = service.SubmitRequest(Request(SessionPermission.RemoteControl), out var id);
    Assert(result == SessionApprovalResult.Accepted && id != Guid.Empty, "request accepted");
    Assert(service.PendingRequests.Count == 1, "request queued");
});
Run("view-only request cannot be upgraded to remote control", () =>
{
    var service = new SessionApprovalService();
    service.SubmitRequest(Request(SessionPermission.ViewOnly), out var id);
    Assert(service.Approve(id, SessionPermission.RemoteControl) == SessionApprovalResult.PermissionEscalationDenied, "upgrade denied");
    Assert(service.PendingRequests.Count == 1, "request remains pending");
});
Run("approved session uses only the explicitly granted permission", () =>
{
    var service = new SessionApprovalService();
    service.SubmitRequest(Request(SessionPermission.RemoteControl), out var id);
    Assert(service.Approve(id, SessionPermission.ViewOnly) == SessionApprovalResult.Accepted, "view-only approved");
    Assert(service.ActiveSession?.Permission == SessionPermission.ViewOnly, "granted permission stored");
    Assert(service.PendingRequests.Count == 0, "request removed");
});
Run("only one active session is allowed", () =>
{
    var service = new SessionApprovalService();
    service.SubmitRequest(Request(SessionPermission.RemoteControl), out var first);
    Assert(service.Approve(first, SessionPermission.ViewOnly) == SessionApprovalResult.Accepted, "first approved");
    Assert(service.SubmitRequest(Request(SessionPermission.ViewOnly), out _) == SessionApprovalResult.AlreadyActive, "second blocked");
});
Run("host can pause resume and end an active session", () =>
{
    var service = new SessionApprovalService();
    service.SubmitRequest(Request(SessionPermission.RemoteControl), out var id);
    service.Approve(id, SessionPermission.RemoteControl);
    Assert(service.PauseActiveSession(), "pause");
    Assert(service.ActiveSession?.State == SessionState.Paused, "paused state");
    Assert(service.ResumeActiveSession(), "resume");
    Assert(service.ActiveSession?.State == SessionState.Active, "active state");
    Assert(service.EndActiveSession(), "end");
    Assert(service.ActiveSession is null, "session cleared");
});
Run("rejected requests cannot be approved later", () =>
{
    var service = new SessionApprovalService();
    service.SubmitRequest(Request(SessionPermission.ViewOnly), out var id);
    Assert(service.Reject(id) == SessionApprovalResult.Accepted, "reject");
    Assert(service.Approve(id, SessionPermission.ViewOnly) == SessionApprovalResult.NotFound, "rejected request unavailable");
});
Run("invalid session requests are rejected", () =>
{
    var service = new SessionApprovalService();
    Assert(service.SubmitRequest(null, out _) == SessionApprovalResult.InvalidRequest, "null request");
    Assert(service.SubmitRequest(Request(SessionPermission.ViewOnly) with { DeviceName = " " }, out _) == SessionApprovalResult.InvalidRequest, "blank name");
});
await RunAsync("LAN frames round-trip with a bounded length prefix", async () =>
{
    await using var stream = new MemoryStream();
    await LanProtocolCodec.WriteFrameAsync(stream, new ProtocolTestMessage("pair", 1));
    stream.Position = 0;
    var payload = await LanProtocolCodec.ReadFrameAsync(stream);
    var message = JsonSerializer.Deserialize<ProtocolTestMessage>(payload);
    Assert(message == new ProtocolTestMessage("pair", 1), "frame payload");
});

await RunAsync("LAN codec rejects oversized incoming frames", async () =>
{
    await using var stream = new MemoryStream(new byte[] { 0, 0, 0x40, 0x01 });
    await AssertThrowsAsync<InvalidDataException>(() => LanProtocolCodec.ReadFrameAsync(stream));
});

await RunAsync("LAN codec rejects truncated incoming frames", async () =>
{
    await using var stream = new MemoryStream(new byte[] { 0, 0, 0, 4, 1, 2 });
    await AssertThrowsAsync<EndOfStreamException>(() => LanProtocolCodec.ReadFrameAsync(stream));
});

await RunAsync("LAN codec rejects oversized outgoing messages", async () =>
{
    await using var stream = new MemoryStream();
    await AssertThrowsAsync<InvalidDataException>(() => LanProtocolCodec.WriteFrameAsync(stream, new string('x', LanProtocolCodec.MaximumFrameLength)));
});


await RunAsync("LAN host keeps an approved TLS session open and streams binary screen frames", async () =>
{
    var pairing = new PairingCodeService();
    var approvals = new SessionApprovalService();
    var expectedFrame = new byte[] { 0xFF, 0xD8, 0x10, 0x20, 0xFF, 0xD9 };
    await using var host = new LanHostService(pairing, approvals, IPAddress.Loopback, 0, _ => Task.FromResult(expectedFrame));
    var requestReceived = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
    var sessionEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    host.RequestReceived += _ => requestReceived.TrySetResult(approvals.PendingRequests.Single().Key);
    host.StatusChanged += status =>
    {
        if (status.StartsWith("Remote session ended.", StringComparison.Ordinal))
            sessionEnded.TrySetResult();
    };
    host.Start();
    var code = pairing.CreateCode();
    var port = int.Parse(host.Endpoint[(host.Endpoint.LastIndexOf(':') + 1)..]);
    var clientTask = LanPairingClient.ConnectAsync("127.0.0.1", port, host.CertificateFingerprint, "Integration Viewer", code, "ViewOnly");
    var requestId = await requestReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
    var approval = approvals.Approve(requestId, SessionPermission.ViewOnly);
    host.ResolveRequest(requestId, approval == SessionApprovalResult.Accepted, SessionPermission.ViewOnly);
    await using (var connection = await clientTask.WaitAsync(TimeSpan.FromSeconds(5)))
    {
        Assert(connection.Response.Status == "approved" && connection.Response.Detail == "ViewOnly", "host approval response");
        var frame = await connection.ReadNextFrameAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert(frame.SequenceEqual(expectedFrame), "streamed binary frame payload");
        Assert(approvals.ActiveSession is not null, "approved session remains active while viewer is connected");
        Assert(approvals.PauseActiveSession(), "host pauses the approved session");
        using (var pauseTimeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(700)))
            await AssertThrowsAsync<OperationCanceledException>(() => connection.ReadNextFrameAsync(pauseTimeout.Token));
        Assert(approvals.ResumeActiveSession(), "host resumes the approved session");
        var resumedFrame = await connection.ReadNextFrameAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert(resumedFrame.SequenceEqual(expectedFrame), "screen frames resume after host resumes session");
        host.EndActiveSession();
        await AssertThrowsAsync<EndOfStreamException>(() => connection.ReadNextFrameAsync().WaitAsync(TimeSpan.FromSeconds(5)));
    }
    await sessionEnded.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Assert(approvals.ActiveSession is null, "host end-session control clears the active session");
});

await RunAsync("LAN host returns an explicit rejection", async () =>
{
    var pairing = new PairingCodeService();
    var approvals = new SessionApprovalService();
    await using var host = new LanHostService(pairing, approvals, IPAddress.Loopback, 0);
    var requestReceived = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
    host.RequestReceived += _ => requestReceived.TrySetResult(approvals.PendingRequests.Single().Key);
    host.Start();
    var code = pairing.CreateCode();
    var port = int.Parse(host.Endpoint[(host.Endpoint.LastIndexOf(':') + 1)..]);
    var clientTask = LanPairingClient.PairAsync("127.0.0.1", port, host.CertificateFingerprint, "Integration Viewer", code, "ViewOnly");
    var requestId = await requestReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
    var rejected = approvals.Reject(requestId);
    host.ResolveRequest(requestId, false, SessionPermission.ViewOnly);
    var response = await clientTask.WaitAsync(TimeSpan.FromSeconds(5));
    Assert(rejected == SessionApprovalResult.Accepted && response.Status == "rejected", "host rejection response");
});

await RunAsync("LAN viewer rejects a changed certificate fingerprint", async () =>
{
    var pairing = new PairingCodeService();
    var approvals = new SessionApprovalService();
    await using var host = new LanHostService(pairing, approvals, IPAddress.Loopback, 0);
    host.Start();
    var port = int.Parse(host.Endpoint[(host.Endpoint.LastIndexOf(':') + 1)..]);
    await AssertThrowsAsync<AuthenticationException>(() => LanPairingClient.PairAsync(
        "127.0.0.1", port, new string('0', 64), "Integration Viewer", pairing.CreateCode(), "ViewOnly"));
    Assert(approvals.PendingRequests.Count == 0, "untrusted viewer did not reach pairing approval");
});

await RunAsync("LAN host rejects an invalid pairing code", async () =>
{
    var pairing = new PairingCodeService();
    var approvals = new SessionApprovalService();
    await using var host = new LanHostService(pairing, approvals, IPAddress.Loopback, 0);
    host.Start();
    var port = int.Parse(host.Endpoint[(host.Endpoint.LastIndexOf(':') + 1)..]);
    var response = await LanPairingClient.PairAsync(
        "127.0.0.1", port, host.CertificateFingerprint, "Integration Viewer", "INVALID!", "ViewOnly");
    Assert(response.Status == "rejected" && response.Detail == "pairing_code_rejected", "invalid code response");
});


await RunAsync("LAN host requires explicit host approval for remote-control requests", async () =>
{
    var pairing = new PairingCodeService();
    var approvals = new SessionApprovalService();
    await using var host = new LanHostService(pairing, approvals, IPAddress.Loopback, 0);
    var requestReceived = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
    host.RequestReceived += _ => requestReceived.TrySetResult(approvals.PendingRequests.Single().Key);
    host.Start();
    var port = int.Parse(host.Endpoint[(host.Endpoint.LastIndexOf(':') + 1)..]);
    var clientTask = LanPairingClient.PairAsync("127.0.0.1", port, host.CertificateFingerprint, "Integration Viewer", pairing.CreateCode(), "RemoteControl");
    var requestId = await requestReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Assert(approvals.PendingRequests.Single().Value.RequestedPermission == SessionPermission.RemoteControl, "control permission is visible to host");
    Assert(approvals.Approve(requestId, SessionPermission.ViewOnly) == SessionApprovalResult.Accepted, "host can downgrade to view-only");
    host.ResolveRequest(requestId, true, SessionPermission.ViewOnly);
    var response = await clientTask.WaitAsync(TimeSpan.FromSeconds(5));
    Assert(response.Status == "approved" && response.Detail == "ViewOnly", "view-only approval returned for control-capable request");
    Assert(approvals.ActiveSession is null, "viewer disconnect ends approved session");
});

await RunAsync("LAN host stop closes connected viewers and clears the active session", async () =>
{
    var pairing = new PairingCodeService();
    var approvals = new SessionApprovalService();
    var frame = new byte[] { 9, 8, 7, 6 };
    await using var host = new LanHostService(pairing, approvals, IPAddress.Loopback, 0, _ => Task.FromResult(frame));
    var requestReceived = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
    host.RequestReceived += _ => requestReceived.TrySetResult(approvals.PendingRequests.Single().Key);
    host.Start();
    var port = int.Parse(host.Endpoint[(host.Endpoint.LastIndexOf(':') + 1)..]);
    var clientTask = LanPairingClient.ConnectAsync("127.0.0.1", port, host.CertificateFingerprint, "Integration Viewer", pairing.CreateCode(), "ViewOnly");
    var requestId = await requestReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
    var approval = approvals.Approve(requestId, SessionPermission.ViewOnly);
    host.ResolveRequest(requestId, approval == SessionApprovalResult.Accepted, SessionPermission.ViewOnly);
    await using var connection = await clientTask.WaitAsync(TimeSpan.FromSeconds(5));
    Assert(connection.Response.Status == "approved", "viewer approved before host shutdown");
    var firstFrame = await connection.ReadNextFrameAsync().WaitAsync(TimeSpan.FromSeconds(5));
    Assert(firstFrame.SequenceEqual(frame), "viewer receives frame before shutdown");
    await host.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
    Assert(approvals.ActiveSession is null, "host shutdown clears the active session");
    Assert(!host.IsRunning, "host listener stopped");
});


Run("frame pacing targets five frames per second for fast small frames", () =>
{
    var delay = FramePacingPolicy.GetDelay(TimeSpan.FromMilliseconds(50), 100 * 1024);
    Assert(delay == TimeSpan.FromMilliseconds(150), "fast frame pacing delay");
});

Run("frame pacing slows down for larger frames", () =>
{
    var delay = FramePacingPolicy.GetDelay(TimeSpan.FromMilliseconds(100), 400 * 1024);
    Assert(delay == TimeSpan.FromMilliseconds(233), "large frame pacing delay");
});

Run("frame pacing slows down for expensive capture and send cycles", () =>
{
    var delay = FramePacingPolicy.GetDelay(TimeSpan.FromMilliseconds(200), 100 * 1024);
    Assert(delay == TimeSpan.FromMilliseconds(133), "slow cycle pacing delay");
});

Run("frame pacing never adds a delay after a slow frame", () =>
{
    var delay = FramePacingPolicy.GetDelay(TimeSpan.FromMilliseconds(600), 900 * 1024);
    Assert(delay == TimeSpan.Zero, "over-budget frame has no extra delay");
});

Run("frame pacing rejects invalid inputs", () =>
{
    AssertThrows<ArgumentOutOfRangeException>(() => FramePacingPolicy.GetDelay(TimeSpan.FromMilliseconds(-1), 10));
    AssertThrows<ArgumentOutOfRangeException>(() => FramePacingPolicy.GetDelay(TimeSpan.Zero, -1));
});

Console.WriteLine($"Passed {passed} Redro Connect tests.");

SessionRequest Request(SessionPermission permission) =>
    new("Test Device", "test-device-01", DateTimeOffset.UtcNow, permission);

void Run(string name, Action test)
{
    test();
    passed++;
    Console.WriteLine($"PASS {name}");
}

static void Assert(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void AssertThrows<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

async Task RunAsync(string name, Func<Task> test)
{
    await test();
    passed++;
    Console.WriteLine($"PASS {name}");
}

static async Task AssertThrowsAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

sealed record ProtocolTestMessage(string Type, int ProtocolVersion);
