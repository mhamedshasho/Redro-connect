using System.Security.Cryptography;
using System.Text;

namespace RedroConnect.Host.Services;

public enum PairingCodeResult
{
    Accepted,
    NoActiveCode,
    Expired,
    Invalid,
    AttemptsExceeded
}

public sealed class PairingCodeService
{
    private static readonly char[] Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ".ToCharArray();
    private readonly object _sync = new();
    private string? _activeCode;
    private DateTimeOffset _expiresAt;
    private int _failedAttempts;

    public string CreateCode(int length = 8, TimeSpan? lifetime = null)
    {
        if (length is < 6 or > 12)
            throw new ArgumentOutOfRangeException(nameof(length));

        var duration = lifetime ?? TimeSpan.FromMinutes(2);
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(10))
            throw new ArgumentOutOfRangeException(nameof(lifetime));

        var code = string.Create(length, Alphabet, static (span, alphabet) =>
        {
            for (var index = 0; index < span.Length; index++)
                span[index] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        });

        lock (_sync)
        {
            _activeCode = code;
            _expiresAt = DateTimeOffset.UtcNow.Add(duration);
            _failedAttempts = 0;
        }

        return code;
    }

    public PairingCodeResult TryConsumeCode(string? candidate)
    {
        lock (_sync)
        {
            if (_activeCode is null)
                return PairingCodeResult.NoActiveCode;

            if (DateTimeOffset.UtcNow >= _expiresAt)
            {
                ClearCode();
                return PairingCodeResult.Expired;
            }

            var normalized = candidate?.Trim().ToUpperInvariant() ?? string.Empty;
            var expectedBytes = Encoding.ASCII.GetBytes(_activeCode);
            var candidateBytes = Encoding.ASCII.GetBytes(normalized);
            var matches = candidateBytes.Length == expectedBytes.Length &&
                          CryptographicOperations.FixedTimeEquals(candidateBytes, expectedBytes);

            if (!matches)
            {
                _failedAttempts++;
                if (_failedAttempts >= 5)
                {
                    ClearCode();
                    return PairingCodeResult.AttemptsExceeded;
                }

                return PairingCodeResult.Invalid;
            }

            ClearCode();
            return PairingCodeResult.Accepted;
        }
    }

    public void Revoke()
    {
        lock (_sync)
            ClearCode();
    }

    private void ClearCode()
    {
        _activeCode = null;
        _expiresAt = default;
        _failedAttempts = 0;
    }
}
