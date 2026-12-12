using CareLoop.LedgerGateway.Domain;
using CareLoop.Platform;

namespace CareLoop.LedgerGateway.Tests;

/// <summary>The in-memory ledger must refuse what the chaincode refuses; these mirror ledger/chaincode/test case by case.</summary>
public sealed class LedgerRulesTests
{
    private static readonly string Patient = new('a', 64);
    private static readonly string Pointer = new('b', 64);
    private readonly InMemoryWorldState world = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private InMemoryLedger As(string msp) => new(world, msp, clock);

    private static async Task<string> Refused(Func<Task> act) => (await Assert.ThrowsAsync<DomainRuleViolation>(act)).Code;

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_001_no_record_means_no_consent()
    {
        Assert.False(await As("HospitalMSP").IsAllowedAsync(Patient, "referral", "SpecialistClinicMSP", ct));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_002_data_stops_the_moment_consent_is_revoked()
    {
        var hospital = As("HospitalMSP");
        await hospital.GrantConsentAsync(Patient, "referral", "SpecialistClinicMSP", ct);
        Assert.True(await hospital.IsAllowedAsync(Patient, "referral", "SpecialistClinicMSP", ct));

        await hospital.RevokeConsentAsync(Patient, "referral", "SpecialistClinicMSP", ct);

        Assert.False(await As("SpecialistClinicMSP").IsAllowedAsync(Patient, "referral", "SpecialistClinicMSP", ct));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_004_only_the_custodian_organisation_may_revoke_or_regrant()
    {
        await As("HospitalMSP").GrantConsentAsync(Patient, "dispensing", "PharmacyMSP", ct);

        Assert.Equal("not-custodian", await Refused(() => As("ImagingCentreMSP").RevokeConsentAsync(Patient, "dispensing", "PharmacyMSP", ct)));
        Assert.Equal("not-custodian", await Refused(() => As("ImagingCentreMSP").GrantConsentAsync(Patient, "dispensing", "PharmacyMSP", ct)));
        Assert.Equal("self-consent", await Refused(() => As("PharmacyMSP").GrantConsentAsync(Patient, "dispensing", "PharmacyMSP", ct)));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_005_a_replayed_grant_changes_nothing_and_a_replayed_send_is_refused()
    {
        var hospital = As("HospitalMSP");
        var first = await hospital.GrantConsentAsync(Patient, "treatment", "SpecialistClinicMSP", ct);
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(first, await hospital.GrantConsentAsync(Patient, "treatment", "SpecialistClinicMSP", ct));

        await hospital.SendReferralAsync("ref-1", Patient, "SpecialistClinicMSP", Pointer, ct);
        Assert.Equal("exists", await Refused(() => hospital.SendReferralAsync("ref-1", Patient, "SpecialistClinicMSP", Pointer, ct)));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_006_refuses_anything_but_a_salted_hash_as_the_patient_reference()
    {
        Assert.Equal("invalid-argument", await Refused(() => As("HospitalMSP").GrantConsentAsync(Guid.NewGuid().ToString(), "treatment", "PharmacyMSP", ct)));
        Assert.Equal("invalid-argument", await Refused(() => As("HospitalMSP").GrantConsentAsync(Patient, "marketing", "PharmacyMSP", ct)));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_007_the_sender_cannot_accept_its_own_referral_and_a_third_organisation_cannot_touch_it()
    {
        await As("HospitalMSP").SendReferralAsync("ref-2", Patient, "SpecialistClinicMSP", Pointer, ct);

        Assert.Equal("not-party", await Refused(() => As("HospitalMSP").MoveReferralAsync("ref-2", "accepted", ct)));
        Assert.Equal("not-party", await Refused(() => As("PharmacyMSP").MoveReferralAsync("ref-2", "closed", ct)));
        Assert.Equal("not-found", await Refused(() => As("PharmacyMSP").ReferralPointerAsync("ref-2", ct)));
        Assert.Equal(Pointer, await As("SpecialistClinicMSP").ReferralPointerAsync("ref-2", ct));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_008_a_referral_moves_sent_accepted_seen_closed_and_skipping_or_reversing_is_refused()
    {
        await As("HospitalMSP").SendReferralAsync("ref-3", Patient, "SpecialistClinicMSP", Pointer, ct);
        var clinic = As("SpecialistClinicMSP");

        Assert.Equal("invalid-transition", await Refused(() => clinic.MoveReferralAsync("ref-3", "seen", ct)));
        await clinic.MoveReferralAsync("ref-3", "accepted", ct);
        await clinic.MoveReferralAsync("ref-3", "seen", ct);
        Assert.Equal("invalid-transition", await Refused(() => clinic.MoveReferralAsync("ref-3", "accepted", ct)));
        var closed = await As("HospitalMSP").MoveReferralAsync("ref-3", "closed", ct);

        Assert.Equal(["sent", "accepted", "seen", "closed"], closed.History.Select(h => h.State));
        Assert.Equal("invalid-transition", await Refused(() => clinic.MoveReferralAsync("ref-3", "seen", ct)));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_LED_003_a_changed_result_no_longer_matches_and_a_record_is_written_and_approved_once()
    {
        var imaging = As("ImagingCentreMSP");
        var input = new ProvenanceInput("result-1", "imaging", new('1', 64), new('2', 64), new('3', 64), new('4', 64));
        await imaging.RecordProvenanceAsync(input, ct);

        Assert.Equal(new Verification(true, true, false), await imaging.VerifyAsync("result-1", new('4', 64), ct));
        Assert.Equal(new Verification(true, false, false), await imaging.VerifyAsync("result-1", new('5', 64), ct));
        Assert.Equal("exists", await Refused(() => imaging.RecordProvenanceAsync(input with { OutputHash = new('5', 64) }, ct)));

        await imaging.ApproveAsync("result-1", new('6', 64), new('7', 64), ct);
        Assert.Equal("already-approved", await Refused(() => imaging.ApproveAsync("result-1", new('6', 64), new('7', 64), ct)));
        Assert.True((await imaging.VerifyAsync("result-1", new('4', 64), ct)).Approved);
    }
}

public sealed class ClinicianCredentialTests
{
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private async Task<(FakeClinicianCredentials Credentials, string CredentialId)> IssuedAsync(TimeSpan validFor)
    {
        var credentials = new FakeClinicianCredentials(clock);
        var offer = await credentials.OfferIssuanceAsync(new ClinicianLicence(Guid.NewGuid(), "radiologist", clock.GetUtcNow() + validFor), ct);
        return (credentials, offer.RequestId);
    }

    private static async Task<string> PresentAsync(FakeClinicianCredentials credentials, string credentialId)
    {
        var request = await credentials.RequestPresentationAsync(TestContext.Current.CancellationToken);
        credentials.Present(request.RequestId, credentialId);
        return request.RequestId;
    }

    [Fact]
    public async Task a_presented_valid_licence_verifies_once()
    {
        var (credentials, credentialId) = await IssuedAsync(TimeSpan.FromDays(365));
        var requestId = await PresentAsync(credentials, credentialId);

        var clinician = await credentials.VerifyAsync(requestId, ct);

        Assert.Equal(credentialId, clinician?.CredentialId);
        Assert.Null(await credentials.VerifyAsync(requestId, ct)); // EC-VID-003: a presentation backs one approval
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_VID_002_an_expired_or_revoked_licence_does_not_verify()
    {
        var (credentials, expiring) = await IssuedAsync(TimeSpan.FromHours(1));
        var request = await PresentAsync(credentials, expiring);
        clock.Advance(TimeSpan.FromHours(2));
        Assert.Null(await credentials.VerifyAsync(request, ct));

        var (others, revoked) = await IssuedAsync(TimeSpan.FromDays(365));
        others.Revoke(revoked);
        Assert.Null(await others.VerifyAsync(await PresentAsync(others, revoked), ct));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_VID_001_an_open_or_unknown_request_does_not_verify()
    {
        var (credentials, _) = await IssuedAsync(TimeSpan.FromDays(365));
        var open = await credentials.RequestPresentationAsync(ct);

        Assert.Null(await credentials.VerifyAsync(open.RequestId, ct));
        Assert.Null(await credentials.VerifyAsync(Guid.NewGuid().ToString(), ct));
    }
}

public sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset now = now;

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan by) => now += by;
}
