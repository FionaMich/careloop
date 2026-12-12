using System.Collections.Concurrent;

namespace CareLoop.LedgerGateway.Domain;

public sealed record ClinicianLicence(Guid StaffId, string Profession, DateTimeOffset ExpiresAt);

/// <summary>What the wallet is shown: the Request Service's request id and the QR code or deep link URL.</summary>
public sealed record CredentialRequest(string RequestId, string Url);

/// <summary>A clinician whose licence credential was presented and verified. CredentialId is the credential's own id, never a name.</summary>
public sealed record VerifiedClinician(string CredentialId, Guid StaffId, string Profession, DateTimeOffset ExpiresAt);

/// <summary>
/// Clinician licences as Entra Verified ID credentials. Live, the three calls map to the Request Service API:
/// createIssuanceRequest, createPresentationRequest, and the presentation_verified callback stored against its request id.
/// </summary>
public interface IClinicianCredentials
{
    Task<CredentialRequest> OfferIssuanceAsync(ClinicianLicence licence, CancellationToken ct);

    Task<CredentialRequest> RequestPresentationAsync(CancellationToken ct);

    /// <summary>
    /// The verified clinician for a completed presentation, or null when it was never presented, has expired, was revoked
    /// or was already used. A presentation backs one approval only, so a captured request id cannot be replayed.
    /// </summary>
    Task<VerifiedClinician?> VerifyAsync(string requestId, CancellationToken ct);
}

/// <summary>
/// Stands in for Entra Verified ID until Fiona sets up the tenant (ADR 0019). The wallet and the callback are simulated
/// by <see cref="Present"/>; the rules a verifier applies afterwards are the same as live.
/// </summary>
public sealed class FakeClinicianCredentials(TimeProvider clock) : IClinicianCredentials
{
    private readonly ConcurrentDictionary<string, ClinicianLicence> issued = new();
    private readonly ConcurrentDictionary<string, string?> presentations = new();
    private readonly ConcurrentDictionary<string, bool> revoked = new();

    public Task<CredentialRequest> OfferIssuanceAsync(ClinicianLicence licence, CancellationToken ct)
    {
        var credentialId = $"urn:uuid:{Guid.NewGuid()}";
        issued[credentialId] = licence;
        return Task.FromResult(new CredentialRequest(credentialId, $"fake-verified-id://issue/{credentialId}"));
    }

    public Task<CredentialRequest> RequestPresentationAsync(CancellationToken ct)
    {
        var requestId = Guid.NewGuid().ToString();
        presentations[requestId] = null;
        return Task.FromResult(new CredentialRequest(requestId, $"fake-verified-id://present/{requestId}"));
    }

    /// <summary>The wallet presents a held credential for an open request, as the presentation_verified callback would report.</summary>
    public void Present(string requestId, string credentialId)
    {
        if (!presentations.TryUpdate(requestId, credentialId, null))
        {
            throw new InvalidOperationException("no open presentation request with this id");
        }
    }

    public void Revoke(string credentialId) => revoked[credentialId] = true;

    public Task<VerifiedClinician?> VerifyAsync(string requestId, CancellationToken ct)
    {
        if (!presentations.TryRemove(requestId, out var credentialId) || credentialId is null)
        {
            return Task.FromResult<VerifiedClinician?>(null);
        }

        var valid = issued.TryGetValue(credentialId, out var licence) && !revoked.ContainsKey(credentialId) && licence.ExpiresAt > clock.GetUtcNow();
        return Task.FromResult(valid ? new VerifiedClinician(credentialId, licence!.StaffId, licence.Profession, licence.ExpiresAt) : null);
    }
}
