using System.Text.Json;
using CareLoop.EpicIntegration.Domain;
using Microsoft.AspNetCore.DataProtection;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>
/// Encrypts the SMART token set and the PKCE verifier at rest with ASP.NET Core Data Protection. A database dump
/// shows ciphertext; the keys live with the service (local key ring here, Key Vault-protected ring on AKS).
/// </summary>
public sealed class TokenProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector tokens = provider.CreateProtector("CareLoop.EpicIntegration.Tokens.v1");
    private readonly IDataProtector verifiers = provider.CreateProtector("CareLoop.EpicIntegration.PkceVerifier.v1");

    public string Protect(TokenSet set) => tokens.Protect(JsonSerializer.Serialize(set));

    public TokenSet Unprotect(string protectedTokens) =>
        JsonSerializer.Deserialize<TokenSet>(tokens.Unprotect(protectedTokens)) ?? throw new InvalidOperationException("Token set unreadable.");

    public string ProtectVerifier(string verifier) => verifiers.Protect(verifier);

    public string UnprotectVerifier(string protectedVerifier) => verifiers.Unprotect(protectedVerifier);
}
