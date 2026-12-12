using System.Security.Cryptography;
using System.Text;
using CareLoop.LedgerGateway.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CareLoop.LedgerGateway.Api;

public sealed record ConsentRequest(Guid PatientId, string Purpose, string Recipient);

public sealed record ConsentCheck(bool Allowed);

/// <summary>The pointer is the hash of the off-chain referral's location; it goes only to the two parties' collection.</summary>
public sealed record SendReferralRequest(string ReferralId, Guid PatientId, string To, string Pointer);

public sealed record MoveReferralRequest(string State);

/// <summary>A clinician approves with a Verified ID presentation; the ledger stores only hashes of it.</summary>
public sealed record ApproveRequest(string ApprovalHash, string Presentation);

public static class LedgerGatewayApi
{
    public static RouteGroupBuilder MapLedgerGatewayApi(this RouteGroupBuilder v1)
    {
        v1.MapPost("/consents", async (ConsentRequest req, PatientRefs refs, ILedger ledger, CancellationToken ct) =>
            TypedResults.Ok(await ledger.GrantConsentAsync(await refs.RefAsync(req.PatientId, ct), req.Purpose, req.Recipient, ct)));

        v1.MapPost("/consents/revoke", async Task<Results<Ok<Consent>, NotFound>> (ConsentRequest req, PatientRefs refs, ILedger ledger, CancellationToken ct) =>
            await refs.ExistingRefAsync(req.PatientId, ct) is { } patientRef
                ? TypedResults.Ok(await ledger.RevokeConsentAsync(patientRef, req.Purpose, req.Recipient, ct))
                : TypedResults.NotFound());

        // Every service asks this before data leaves it. No salt means no consent was ever recorded, or it was erased.
        v1.MapGet("/consents/check", async (Guid patientId, string purpose, string recipient, PatientRefs refs, ILedger ledger, CancellationToken ct) =>
            TypedResults.Ok(new ConsentCheck(await refs.ExistingRefAsync(patientId, ct) is { } patientRef && await ledger.IsAllowedAsync(patientRef, purpose, recipient, ct))));

        v1.MapPost("/referrals", async (SendReferralRequest req, PatientRefs refs, ILedger ledger, CancellationToken ct) =>
            TypedResults.Ok(await ledger.SendReferralAsync(req.ReferralId, await refs.RefAsync(req.PatientId, ct), req.To, req.Pointer, ct)));

        v1.MapPost("/referrals/{referralId}/state", async (string referralId, MoveReferralRequest req, ILedger ledger, CancellationToken ct) =>
            TypedResults.Ok(await ledger.MoveReferralAsync(referralId, req.State, ct)));

        v1.MapGet("/referrals/{referralId}", async (string referralId, ILedger ledger, CancellationToken ct) =>
            TypedResults.Ok(await ledger.GetReferralAsync(referralId, ct)));

        v1.MapPost("/provenance", async (ProvenanceInput req, ILedger ledger, CancellationToken ct) =>
            TypedResults.Ok(await ledger.RecordProvenanceAsync(req, ct)));

        v1.MapPost("/provenance/{resultId}/approval", async Task<Results<Ok<Provenance>, ProblemHttpResult>> (
            string resultId, ApproveRequest req, IClinicianCredentials credentials, ILedger ledger, CancellationToken ct) =>
        {
            // An unverified clinician never reaches the ledger (EC-VID-001).
            if (await credentials.VerifyAsync(req.Presentation, ct) is not { } clinician)
            {
                return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Clinician credential not verified");
            }

            var clinicianRef = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(clinician.CredentialId)));
            return TypedResults.Ok(await ledger.ApproveAsync(resultId, req.ApprovalHash, clinicianRef, ct));
        });

        v1.MapGet("/provenance/{resultId}/verify", async (string resultId, string outputHash, ILedger ledger, CancellationToken ct) =>
            TypedResults.Ok(await ledger.VerifyAsync(resultId, outputHash, ct)));

        v1.MapDelete("/patients/{patientId:guid}/salt", async Task<Results<NoContent, NotFound>> (Guid patientId, PatientRefs refs, CancellationToken ct) =>
            await refs.EraseAsync(patientId, ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        return v1;
    }
}
