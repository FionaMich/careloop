using System.Text.Json;
using CareLoop.EpicIntegration.Api;
using CareLoop.EpicIntegration.Domain;
using CareLoop.Platform.Logging;
using Hl7.Fhir.Model;
using Wolverine.EntityFrameworkCore;

namespace CareLoop.EpicIntegration.Infrastructure;

public sealed record SyncResult(EpicSummary Summary, FhirSummary Payload);

/// <summary>
/// Reads a linked patient's chart from Epic and stores it as one summary. Every read happens before any write,
/// so a failed sync leaves the previous summary untouched. A 401 is refreshed once; a second 401 surfaces.
/// </summary>
public sealed class EpicSync(
    IDbContextOutbox<EpicIntegrationDb> outbox,
    EpicFhirClient fhir,
    SmartClient smart,
    BackendTokenClient backend,
    TokenProtector protector,
    TimeProvider clock,
    ILogger<EpicSync> logger)
{
    public static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    // shortcut: Epic bundles page at 50 by default; one page per resource covers the sandbox patients. Follow
    // Bundle.link[next] when a real chart overflows a page.
    private const string ConditionQuery = "Condition?patient={0}&category=problem-list-item";
    private const string MedicationQuery = "MedicationRequest?patient={0}&status=active";
    private const string ObservationQuery = "Observation?patient={0}&category=vital-signs&_sort=-date&_count=50";
    private const string AllergyQuery = "AllergyIntolerance?patient={0}";

    private EpicIntegrationDb Db => outbox.DbContext;

    /// <summary>Full sync. Returns null when the patient has no Epic link.</summary>
    public async Task<SyncResult?> SyncAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (await Db.EpicLinks.FindAsync([patientId], cancellationToken) is not { } link)
        {
            return null;
        }

        using var scope = logger.BeginPatientScope(patientId);
        var session = new Session(link, protector.Unprotect(link.ProtectedTokens));
        try
        {
            return await SyncLinkedAsync(session, cancellationToken);
        }
        catch (Exception e) when (e is EpicUnavailableException or EpicUnauthorizedException or EpicReadException or SmartException)
        {
            link.MarkFailed(clock.GetUtcNow());
            await Db.SaveChangesAsync(cancellationToken);
            logger.LogWarning("Epic sync failed: {Reason}", e.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// The poller's path: asks Epic only for Conditions and Observations changed since the watermark; when nothing
    /// changed, moves the watermark without a full read. Returns the new summary when one was stored.
    /// </summary>
    public async Task<SyncResult?> SyncIfChangedAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (await Db.EpicLinks.FindAsync([patientId], cancellationToken) is not { Watermark: { } watermark } link)
        {
            return await SyncAsync(patientId, cancellationToken);
        }

        using var scope = logger.BeginPatientScope(patientId);
        var session = new Session(link, protector.Unprotect(link.ProtectedTokens));
        var startedAt = clock.GetUtcNow();
        var since = $"&_lastUpdated=gt{watermark.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'}";
        var conditions = await ReadAsync<Bundle>(session, string.Format(ConditionQuery, link.EpicPatientId) + since, cancellationToken);
        var observations = await ReadAsync<Bundle>(session, string.Format(ObservationQuery, link.EpicPatientId) + since, cancellationToken);
        if (conditions.Entry.Count == 0 && observations.Entry.Count == 0)
        {
            link.MarkSynced(startedAt, clock.GetUtcNow());
            await Db.SaveChangesAsync(cancellationToken);
            return null;
        }

        return await SyncAsync(patientId, cancellationToken);
    }

    /// <summary>
    /// A live read of what the care-gap rules need (the Patient, problem list and the rules' LOINC observations), with the
    /// same token refresh as a sync. Nothing is stored. Returns null when the patient has no Epic link.
    /// </summary>
    public async Task<(Patient Patient, Bundle Conditions, Bundle Observations)?> ReadCareGapInputsAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (await Db.EpicLinks.FindAsync([patientId], cancellationToken) is not { } link)
        {
            return null;
        }

        var session = new Session(link, protector.Unprotect(link.ProtectedTokens));
        var epicId = link.EpicPatientId;
        var patient = await ReadAsync<Patient>(session, $"Patient/{epicId}", cancellationToken);
        var conditions = await ReadAsync<Bundle>(session, CdsHooksApi.Query(CdsHooksApi.PrefetchTemplates["conditions"], epicId), cancellationToken);
        var observations = await ReadAsync<Bundle>(session, CdsHooksApi.Query(CdsHooksApi.PrefetchTemplates["observations"], epicId), cancellationToken);
        return (patient, conditions, observations);
    }

    private async Task<SyncResult> SyncLinkedAsync(Session session, CancellationToken cancellationToken)
    {
        var link = session.Link;
        var startedAt = clock.GetUtcNow();
        var patient = await ReadAsync<Patient>(session, $"Patient/{link.EpicPatientId}", cancellationToken);
        if (SurvivingPatientId(patient) is { } survivor)
        {
            var previous = link.EpicPatientId;
            if (link.Repoint(survivor))
            {
                await outbox.PublishAsync(new EpicPatientMerged(link.PatientId, previous, survivor));
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            }

            patient = await ReadAsync<Patient>(session, $"Patient/{survivor}", cancellationToken);
        }

        // Read-back check: if Epic changed the Patient while the bundles were read, read them once more (EC-EPIC-004).
        Bundle conditions, medications, observations, allergies;
        for (var attempt = 1; ; attempt++)
        {
            var versionBefore = patient.Meta?.VersionId;
            conditions = await ReadAsync<Bundle>(session, string.Format(ConditionQuery, link.EpicPatientId), cancellationToken);
            medications = await ReadAsync<Bundle>(session, string.Format(MedicationQuery, link.EpicPatientId), cancellationToken);
            observations = await ReadAsync<Bundle>(session, string.Format(ObservationQuery, link.EpicPatientId), cancellationToken);
            allergies = await ReadAsync<Bundle>(session, string.Format(AllergyQuery, link.EpicPatientId), cancellationToken);
            patient = await ReadAsync<Patient>(session, $"Patient/{link.EpicPatientId}", cancellationToken);
            if (patient.Meta?.VersionId == versionBefore || attempt == 2)
            {
                break;
            }
        }

        var payload = FhirSummaryMapper.Map(conditions, medications, observations, allergies);
        var now = clock.GetUtcNow();
        var summary = await Db.EpicSummaries.FindAsync([link.PatientId], cancellationToken);
        if (summary is null)
        {
            summary = EpicSummary.Create(link.PatientId);
            Db.EpicSummaries.Add(summary);
        }

        summary.Store(link.EpicPatientId, patient.Meta?.VersionId, JsonSerializer.Serialize(payload, PayloadJson),
            payload.Conditions.Count, payload.Medications.Count, observations.Entry.Count, now);
        link.MarkSynced(startedAt, now);
        await outbox.PublishAsync(new EpicSummarySynced(link.PatientId, link.EpicPatientId, summary.ConditionCount, summary.MedicationCount, summary.ObservationCount, now));
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        return new SyncResult(summary, payload);
    }

    /// <summary>An inactive Patient with a <c>replaced-by</c> link was merged; the link names the survivor.</summary>
    private static string? SurvivingPatientId(Patient patient)
    {
        if (patient.Active != false)
        {
            return null;
        }

        var reference = patient.Link.FirstOrDefault(l => l.Type == Patient.LinkType.ReplacedBy)?.Other?.Reference;
        return reference?.Split('/').LastOrDefault();
    }

    private async Task<T> ReadAsync<T>(Session session, string relativePath, CancellationToken cancellationToken)
        where T : Resource
    {
        if (session.Tokens.Backend)
        {
            try
            {
                return await fhir.ReadAsync<T>(session.Link.BaseUri, await backend.GetAccessTokenAsync(cancellationToken), relativePath, cancellationToken);
            }
            catch (EpicUnauthorizedException)
            {
                backend.Invalidate();
                return await fhir.ReadAsync<T>(session.Link.BaseUri, await backend.GetAccessTokenAsync(cancellationToken), relativePath, cancellationToken);
            }
        }

        try
        {
            return await fhir.ReadAsync<T>(session.Link.BaseUri, session.Tokens.AccessToken, relativePath, cancellationToken);
        }
        catch (EpicUnauthorizedException) when (!session.Refreshed && session.Tokens.RefreshToken is { } refreshToken)
        {
            session.Refreshed = true;
            var configuration = await smart.DiscoverAsync(session.Link.BaseUri, cancellationToken);
            session.Tokens = await smart.RefreshAsync(configuration.TokenEndpoint, refreshToken, session.Tokens.EpicPatientId, cancellationToken);
            session.Link.StoreTokens(protector.Protect(session.Tokens));
            await Db.SaveChangesAsync(cancellationToken);
            return await fhir.ReadAsync<T>(session.Link.BaseUri, session.Tokens.AccessToken, relativePath, cancellationToken);
        }
    }

    private sealed class Session(EpicLink link, TokenSet tokens)
    {
        public EpicLink Link { get; } = link;

        public TokenSet Tokens { get; set; } = tokens;

        public bool Refreshed { get; set; }
    }
}
