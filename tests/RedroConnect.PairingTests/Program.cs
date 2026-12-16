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
Console.WriteLine($"Passed {passed} pairing tests.");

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
