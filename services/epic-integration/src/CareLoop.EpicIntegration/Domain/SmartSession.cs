using System.Security.Cryptography;

namespace CareLoop.EpicIntegration.Domain;

/// <summary>
/// One SMART App Launch in flight, keyed by the OAuth <c>state</c>. The CareLoop patient who started it is fixed
/// here, so the callback can never be bound to a different patient. Used once, then marked complete.
/// </summary>
public sealed class SmartSession
{
    private SmartSession()
    {
    }

    public string State { get; private set; } = "";

    public Guid PatientId { get; private set; }

    public string Issuer { get; private set; } = "";

    public string RedirectUri { get; private set; } = "";

    /// <summary>
    /// The Epic patient a clinician chose before a standalone sign-in, where Epic's token names no patient. Linked only
    /// after a read of that chart with the new token succeeds; a token that names a patient always wins over it.
    /// </summary>
    public string? RequestedEpicPatientId { get; private set; }

    /// <summary>The PKCE verifier, data-protected: the token exchange needs it back in clear, so it cannot be a hash.</summary>
    public string ProtectedVerifier { get; private set; } = "";

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public static SmartSession Start(Guid patientId, Uri issuer, string redirectUri, string protectedVerifier, DateTimeOffset now, TimeSpan lifetime, string? requestedEpicPatientId = null) => new()
    {
        State = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
        PatientId = patientId,
        Issuer = issuer.AbsoluteUri,
        RedirectUri = redirectUri,
        RequestedEpicPatientId = requestedEpicPatientId,
        ProtectedVerifier = protectedVerifier,
        CreatedAt = now,
        ExpiresAt = now + lifetime,
    };

    public bool IsUsable(DateTimeOffset now) => CompletedAt is null && now < ExpiresAt;

    public void Complete(DateTimeOffset now) => CompletedAt = now;
}
