using System.Security.Cryptography;

namespace UrlShortener.Api.Common;

public static class CodeGenerator
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    private const int Length = 7;

    // 62^7 possible codes (~3.5 trillion) - collisions are checked for and retried by the caller
    // anyway, but at this size they're rare enough not to worry about in practice.
    public static string Generate()
    {
        Span<byte> bytes = stackalloc byte[Length];
        RandomNumberGenerator.Fill(bytes);

        Span<char> code = stackalloc char[Length];
        for (var i = 0; i < Length; i++)
        {
            code[i] = Alphabet[bytes[i] % Alphabet.Length];
        }

        return new string(code);
    }
}
