using System.Security.Cryptography;
using System.Text;

namespace CareLoop.EpicIntegration.Domain;

/// <summary>RFC 7636 Proof Key for Code Exchange, S256 only. The verifier never leaves this service unprotected.</summary>
public static class Pkce
{
    /// <summary>64 random bytes give an 86-character base64url verifier, inside the 43 to 128 the RFC allows.</summary>
    public static string NewVerifier() => Base64UrlEncode(RandomNumberGenerator.GetBytes(64));

    public static string Challenge(string verifier) => Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static bool IsValidVerifier(string verifier) =>
        verifier.Length is >= 43 and <= 128 && verifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~');

    private static string Base64UrlEncode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
