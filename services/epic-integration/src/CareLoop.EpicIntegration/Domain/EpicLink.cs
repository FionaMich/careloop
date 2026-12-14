namespace CareLoop.EpicIntegration.Domain;

/// <summary>
/// The SMART token response, kept only in protected form (see TokenProtector). Never logged, never in an event.
/// A <paramref name="Backend"/> set holds no token: reads use the service's own backend token instead.
/// </summary>
public sealed record TokenSet(string AccessToken, string? RefreshToken, DateTimeOffset ExpiresAt, string? Scope, string EpicPatientId, string? FhirUser, bool Backend = false)
{
    public static TokenSet ForBackend(string epicPatientId) => new("", null, DateTimeOffset.MaxValue, null, epicPatientId, null, Backend: true);
}

/// <summary>
/// One CareLoop patient's connection to one Epic patient record. The CareLoop patient id is the identity that
/// started the SMART launch; the Epic id is whatever Epic returned, and it moves when Epic merges records.
/// </summary>
public sealed class EpicLink
{
    private EpicLink()
    {
    }

    public Guid PatientId { get; private set; }

    public string EpicPatientId { get; private set; } = "";

    /// <summary>The SMART issuer (FHIR base URL) with a trailing slash, so relative resource paths resolve under it.</summary>
    public string EpicBaseUrl { get; private set; } = "";

    public DateTimeOffset LinkedAt { get; private set; }

    public DateTimeOffset? LastSyncedAt { get; private set; }

    /// <summary>Changes after this instant have not been read; the poller asks Epic for <c>_lastUpdated=gt</c> this.</summary>
    public DateTimeOffset? Watermark { get; private set; }

    public DateTimeOffset? LastSyncFailedAt { get; private set; }

    public string ProtectedTokens { get; private set; } = "";

    public static EpicLink Create(Guid patientId, string epicPatientId, Uri baseUrl, string protectedTokens, DateTimeOffset now) =>
        new() { PatientId = patientId, EpicPatientId = epicPatientId, EpicBaseUrl = WithTrailingSlash(baseUrl), ProtectedTokens = protectedTokens, LinkedAt = now };

    /// <summary>A fresh sign-in replaces the tokens and may point at a different issuer or Epic patient.</summary>
    public void Relink(string epicPatientId, Uri baseUrl, string protectedTokens, DateTimeOffset now)
    {
        (EpicPatientId, EpicBaseUrl, ProtectedTokens, LinkedAt) = (epicPatientId, WithTrailingSlash(baseUrl), protectedTokens, now);
        (LastSyncedAt, Watermark, LastSyncFailedAt) = (null, null, null);
    }

    public void StoreTokens(string protectedTokens) => ProtectedTokens = protectedTokens;

    /// <summary>Epic merged this record into another: follow the surviving id. Returns false when already pointing at it.</summary>
    public bool Repoint(string survivingEpicPatientId)
    {
        if (EpicPatientId == survivingEpicPatientId)
        {
            return false;
        }

        EpicPatientId = survivingEpicPatientId;
        return true;
    }

    /// <summary>The watermark is when the reads started, not finished, so a change made during the reads is seen next time.</summary>
    public void MarkSynced(DateTimeOffset readsStartedAt, DateTimeOffset now) => (LastSyncedAt, Watermark, LastSyncFailedAt) = (now, readsStartedAt, null);

    public void MarkFailed(DateTimeOffset now) => LastSyncFailedAt = now;

    public Uri BaseUri => new(EpicBaseUrl);

    private static string WithTrailingSlash(Uri baseUrl) => baseUrl.AbsoluteUri.EndsWith('/') ? baseUrl.AbsoluteUri : baseUrl.AbsoluteUri + "/";
}
