using System.Security.Cryptography;

namespace RedroConnect.Host.Services;

public sealed class PairingCodeService
{
    private static readonly char[] Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ".ToCharArray();

    public string CreateCode(int length = 8)
    {
        if (length is < 6 or > 12)
            throw new ArgumentOutOfRangeException(nameof(length));

        return string.Create(length, Alphabet, static (span, alphabet) =>
        {
            for (var index = 0; index < span.Length; index++)
                span[index] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        });
    }
}
