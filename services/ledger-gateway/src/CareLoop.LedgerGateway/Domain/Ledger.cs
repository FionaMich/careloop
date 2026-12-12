using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CareLoop.Platform;

namespace CareLoop.LedgerGateway.Domain;

/// <summary>
/// The care network ledger as the services see it. Every value is a salted hash, an opaque id, an organisation MSP id
/// or a state, the same wire values as the chaincode in ledger/chaincode. The submitting organisation is never an
/// argument: on Fabric it comes from the gateway's certificate, here from the ledger instance's own MSP id.
/// </summary>
public interface ILedger
{
    string Msp { get; }

    Task<Consent> GrantConsentAsync(string patientRef, string purpose, string recipient, CancellationToken ct);

    Task<Consent> RevokeConsentAsync(string patientRef, string purpose, string recipient, CancellationToken ct);

    Task<bool> IsAllowedAsync(string patientRef, string purpose, string recipient, CancellationToken ct);

    Task<Referral> SendReferralAsync(string referralId, string patientRef, string to, string pointer, CancellationToken ct);

    Task<Referral> MoveReferralAsync(string referralId, string next, CancellationToken ct);

    Task<Referral> GetReferralAsync(string referralId, CancellationToken ct);

    Task<string> ReferralPointerAsync(string referralId, CancellationToken ct);

    Task<Provenance> RecordProvenanceAsync(ProvenanceInput input, CancellationToken ct);

    Task<Provenance> ApproveAsync(string resultId, string approvalHash, string clinicianRef, CancellationToken ct);

    Task<Verification> VerifyAsync(string resultId, string outputHash, CancellationToken ct);
}

public sealed record Consent(string PatientRef, string Purpose, string Recipient, string Custodian, string Status, DateTimeOffset GrantedAt, DateTimeOffset? RevokedAt, int Version);

public sealed record ReferralStep(string State, string By, DateTimeOffset At);

public sealed record Referral(string ReferralId, string PatientRef, string From, string To, string State, IReadOnlyList<ReferralStep> History);

public sealed record ProvenanceInput(string ResultId, string Kind, string ModelHash, string DatasetHash, string InputHash, string OutputHash);

public sealed record Approval(string ApprovalHash, string ClinicianRef, string ApprovedBy, DateTimeOffset ApprovedAt);

public sealed record Provenance(string ResultId, string Kind, string ModelHash, string DatasetHash, string InputHash, string OutputHash, string RecordedBy, DateTimeOffset RecordedAt, Approval? Approval);

public sealed record Verification(bool Recorded, bool Matches, bool Approved);

public static partial class LedgerRules
{
    public static readonly string[] Orgs = ["HospitalMSP", "SpecialistClinicMSP", "ImagingCentreMSP", "PharmacyMSP"];

    public static readonly string[] Purposes = ["treatment", "referral", "imaging-review", "dispensing", "research"];

    public static readonly string[] Kinds = ["imaging", "biosignals"];

    /// <summary>Who may move a referral from one state to the next; anything not listed is refused. Same table as the chaincode.</summary>
    public static readonly IReadOnlyDictionary<(string From, string Next), string> Transitions = new Dictionary<(string, string), string>
    {
        [("sent", "accepted")] = "to",
        [("sent", "closed")] = "from",
        [("accepted", "seen")] = "to",
        [("accepted", "closed")] = "either",
        [("seen", "closed")] = "either",
    };

    public static string Hash(string value, string field) =>
        Sha256Hex().IsMatch(value ?? "") ? value! : throw new DomainRuleViolation("invalid-argument", $"{field} must be a 64-character lowercase hex SHA-256");

    public static string Id(string value, string field) =>
        IdPattern().IsMatch(value ?? "") ? value! : throw new DomainRuleViolation("invalid-argument", $"{field} must be 1 to 64 letters, digits, '-' or '_'");

    public static string OneOf(string value, string[] allowed, string field) =>
        allowed.Contains(value) ? value : throw new DomainRuleViolation("invalid-argument", $"{field} must be one of {string.Join(", ", allowed)}");

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Hex();

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex IdPattern();
}

/// <summary>World state shared by every organisation's in-memory ledger, so tests can act as two organisations.</summary>
public sealed class InMemoryWorldState
{
    internal ConcurrentDictionary<(string, string, string), Consent> Consents { get; } = new();

    internal ConcurrentDictionary<string, Referral> Referrals { get; } = new();

    internal ConcurrentDictionary<string, string> Pointers { get; } = new();

    internal ConcurrentDictionary<string, Provenance> Provenance { get; } = new();

    internal object Gate { get; } = new();
}

/// <summary>
/// A test double that applies the chaincode's rules (ADR 0018). State lives in memory and is lost on restart; the Fabric
/// Gateway implementation of <see cref="ILedger"/> replaces it when the network runs.
/// </summary>
public sealed class InMemoryLedger(InMemoryWorldState world, string msp, TimeProvider clock) : ILedger
{
    public string Msp { get; } = LedgerRules.OneOf(msp, LedgerRules.Orgs, "Ledger:Msp");

    public Task<Consent> GrantConsentAsync(string patientRef, string purpose, string recipient, CancellationToken ct)
    {
        var key = ConsentKey(patientRef, purpose, recipient);
        if (key.Item3 == Msp)
        {
            throw new DomainRuleViolation("self-consent", "an organisation does not need consent to read its own records");
        }

        lock (world.Gate)
        {
            var existing = world.Consents.GetValueOrDefault(key);
            if (existing is not null && existing.Custodian != Msp)
            {
                throw new DomainRuleViolation("not-custodian", "only the organisation that first recorded this consent may change it");
            }

            if (existing?.Status == "granted")
            {
                return Task.FromResult(existing); // a replayed grant changes nothing (EC-LED-005)
            }

            var consent = new Consent(key.Item1, key.Item2, key.Item3, Msp, "granted", clock.GetUtcNow(), null, (existing?.Version ?? 0) + 1);
            world.Consents[key] = consent;
            return Task.FromResult(consent);
        }
    }

    public Task<Consent> RevokeConsentAsync(string patientRef, string purpose, string recipient, CancellationToken ct)
    {
        var key = ConsentKey(patientRef, purpose, recipient);
        lock (world.Gate)
        {
            var existing = world.Consents.GetValueOrDefault(key) ?? throw new DomainRuleViolation("not-found", "no consent recorded for this purpose and recipient");
            if (existing.Custodian != Msp)
            {
                throw new DomainRuleViolation("not-custodian", "only the custodian organisation may revoke");
            }

            if (existing.Status == "revoked")
            {
                return Task.FromResult(existing);
            }

            var revoked = existing with { Status = "revoked", RevokedAt = clock.GetUtcNow(), Version = existing.Version + 1 };
            world.Consents[key] = revoked;
            return Task.FromResult(revoked);
        }
    }

    public Task<bool> IsAllowedAsync(string patientRef, string purpose, string recipient, CancellationToken ct) =>
        Task.FromResult(world.Consents.GetValueOrDefault(ConsentKey(patientRef, purpose, recipient))?.Status == "granted");

    public Task<Referral> SendReferralAsync(string referralId, string patientRef, string to, string pointer, CancellationToken ct)
    {
        var rid = LedgerRules.Id(referralId, "referralId");
        var target = LedgerRules.OneOf(to, LedgerRules.Orgs, "to");
        var patient = LedgerRules.Hash(patientRef, "patientRef");
        LedgerRules.Hash(pointer, "pointer");
        if (target == Msp)
        {
            throw new DomainRuleViolation("self-referral", "a referral must go to another organisation");
        }

        var referral = new Referral(rid, patient, Msp, target, "sent", [new ReferralStep("sent", Msp, clock.GetUtcNow())]);
        lock (world.Gate)
        {
            if (!world.Referrals.TryAdd(rid, referral))
            {
                throw new DomainRuleViolation("exists", "referral id already used"); // a replayed Send is refused (EC-LED-005)
            }

            world.Pointers[rid] = pointer;
        }

        return Task.FromResult(referral);
    }

    public Task<Referral> MoveReferralAsync(string referralId, string next, CancellationToken ct)
    {
        lock (world.Gate)
        {
            var referral = RequireReferral(referralId);
            if (!LedgerRules.Transitions.TryGetValue((referral.State, next), out var who))
            {
                throw new DomainRuleViolation("invalid-transition", $"a {referral.State} referral cannot become {next}");
            }

            var allowed = who switch { "from" => [referral.From], "to" => [referral.To], _ => new[] { referral.From, referral.To } };
            if (!allowed.Contains(Msp))
            {
                throw new DomainRuleViolation("not-party", $"{Msp} may not move this referral to {next}");
            }

            var moved = referral with { State = next, History = [.. referral.History, new ReferralStep(next, Msp, clock.GetUtcNow())] };
            world.Referrals[referral.ReferralId] = moved;
            return Task.FromResult(moved);
        }
    }

    public Task<Referral> GetReferralAsync(string referralId, CancellationToken ct) => Task.FromResult(RequireReferral(referralId));

    /// <summary>Only the two parties hold the private collection; anyone else sees nothing, as from their own peer.</summary>
    public Task<string> ReferralPointerAsync(string referralId, CancellationToken ct)
    {
        var referral = RequireReferral(referralId);
        if (Msp != referral.From && Msp != referral.To)
        {
            throw new DomainRuleViolation("not-found", "no pointer visible to this organisation");
        }

        return Task.FromResult(world.Pointers[referral.ReferralId]);
    }

    public Task<Provenance> RecordProvenanceAsync(ProvenanceInput input, CancellationToken ct)
    {
        var record = new Provenance(
            LedgerRules.Id(input.ResultId, "resultId"), LedgerRules.OneOf(input.Kind, LedgerRules.Kinds, "kind"),
            LedgerRules.Hash(input.ModelHash, "modelHash"), LedgerRules.Hash(input.DatasetHash, "datasetHash"),
            LedgerRules.Hash(input.InputHash, "inputHash"), LedgerRules.Hash(input.OutputHash, "outputHash"), Msp, clock.GetUtcNow(), null);
        if (!world.Provenance.TryAdd(record.ResultId, record))
        {
            throw new DomainRuleViolation("exists", "provenance for this result is already recorded and cannot be rewritten");
        }

        return Task.FromResult(record);
    }

    public Task<Provenance> ApproveAsync(string resultId, string approvalHash, string clinicianRef, CancellationToken ct)
    {
        var approval = new Approval(LedgerRules.Hash(approvalHash, "approvalHash"), LedgerRules.Hash(clinicianRef, "clinicianRef"), Msp, clock.GetUtcNow());
        lock (world.Gate)
        {
            var record = world.Provenance.GetValueOrDefault(LedgerRules.Id(resultId, "resultId")) ?? throw new DomainRuleViolation("not-found", "no provenance for this result");
            if (record.Approval is not null)
            {
                throw new DomainRuleViolation("already-approved", "a result is approved once");
            }

            var approved = record with { Approval = approval };
            world.Provenance[record.ResultId] = approved;
            return Task.FromResult(approved);
        }
    }

    public Task<Verification> VerifyAsync(string resultId, string outputHash, CancellationToken ct)
    {
        var record = world.Provenance.GetValueOrDefault(LedgerRules.Id(resultId, "resultId"));
        var given = LedgerRules.Hash(outputHash, "outputHash");
        return Task.FromResult(new Verification(record is not null, record?.OutputHash == given, record?.Approval is not null));
    }

    private static (string, string, string) ConsentKey(string patientRef, string purpose, string recipient) =>
        (LedgerRules.Hash(patientRef, "patientRef"), LedgerRules.OneOf(purpose, LedgerRules.Purposes, "purpose"), LedgerRules.OneOf(recipient, LedgerRules.Orgs, "recipient"));

    private Referral RequireReferral(string referralId) =>
        world.Referrals.GetValueOrDefault(LedgerRules.Id(referralId, "referralId")) ?? throw new DomainRuleViolation("not-found", "no such referral");
}
