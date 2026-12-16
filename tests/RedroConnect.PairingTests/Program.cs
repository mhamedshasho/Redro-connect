using System.Text.Json;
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
