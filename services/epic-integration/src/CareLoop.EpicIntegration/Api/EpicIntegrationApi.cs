using System.Text.Json;
using CareLoop.EpicIntegration.Domain;
using CareLoop.EpicIntegration.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace CareLoop.EpicIntegration.Api;

public sealed record LinkView(Guid PatientId, string EpicPatientId, string EpicBaseUrl, DateTimeOffset LinkedAt, DateTimeOffset? LastSyncedAt)
{
    public static LinkView From(EpicLink l) => new(l.PatientId, l.EpicPatientId, l.EpicBaseUrl, l.LinkedAt, l.LastSyncedAt);
}

/// <summary>Stale when older than Epic:StaleAfter, or when a sync has failed since it was stored.</summary>
public sealed record SummaryView(Guid PatientId, string EpicPatientId, DateTimeOffset SyncedAt, bool Stale, FhirSummary Summary)
{
    public static SummaryView From(EpicSummary s, FhirSummary payload, EpicLink link, TimeSpan staleAfter, DateTimeOffset now) =>
        new(s.PatientId, s.EpicPatientId, s.SyncedAt, now - s.SyncedAt > staleAfter || link.LastSyncFailedAt > s.SyncedAt, payload);
}

public static class EpicIntegrationApi
{
    public static RouteGroupBuilder MapEpicIntegrationApi(this RouteGroupBuilder v1)
    {
        v1.MapGet("/smart/authorize", AuthorizeAsync);
        v1.MapGet("/smart/callback", CallbackAsync);
        v1.MapPost("/patients/{patientId:guid}/epic/sync", SyncAsync);
        v1.MapGet("/patients/{patientId:guid}/epic/summary", GetSummaryAsync);
        return v1;
    }

    /// <summary>
    /// Starts an EHR launch (<c>launch</c> and <c>iss</c> from Epic) or a standalone launch (<c>iss</c> only) for
    /// the signed-in CareLoop patient and redirects the browser to Epic's authorize endpoint with PKCE S256.
    /// </summary>
    private static async Task<Results<RedirectHttpResult, ValidationProblem>> AuthorizeAsync(
        Guid? patientId, string? iss, string? launch, EpicIntegrationDb db, SmartClient smart, TokenProtector protector,
        IOptions<EpicOptions> options, TimeProvider clock, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (patientId is null || patientId == Guid.Empty)
        {
            errors["patientId"] = ["Required."];
        }

        if (!Uri.TryCreate(iss, UriKind.Absolute, out var issuer) || issuer.Scheme is not ("https" or "http"))
        {
            errors["iss"] = ["Required: the FHIR base URL of the launching EHR."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var epic = options.Value;
        var configuration = await smart.DiscoverAsync(issuer!, cancellationToken);
        var verifier = Pkce.NewVerifier();
        var session = SmartSession.Start(patientId!.Value, issuer!, epic.RedirectUri, protector.ProtectVerifier(verifier), clock.GetUtcNow(), epic.SessionLifetime);
        db.SmartSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        var query = new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = epic.ClientId,
            ["redirect_uri"] = epic.RedirectUri,
            ["scope"] = launch is null ? epic.Scopes : $"launch {epic.Scopes}",
            ["state"] = session.State,
            ["aud"] = iss,
            ["code_challenge"] = Pkce.Challenge(verifier),
            ["code_challenge_method"] = "S256",
        };
        if (launch is not null)
        {
            query["launch"] = launch;
        }

        return TypedResults.Redirect(QueryHelpers.AddQueryString(configuration.AuthorizationEndpoint, query));
    }

    /// <summary>Epic redirects here. The code is exchanged with the session's verifier and the link is upserted for the session's patient.</summary>
    private static async Task<Results<Ok<LinkView>, ProblemHttpResult>> CallbackAsync(
        string? code, string? state, string? error, EpicIntegrationDb db, SmartClient smart, TokenProtector protector, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var session = state is null ? null : await db.SmartSessions.FindAsync([state], cancellationToken);
        if (session is null || !session.IsUsable(now))
        {
            return Problem("Unknown or expired launch", "Start the SMART launch again.");
        }

        session.Complete(now);
        if (error is not null || code is null)
        {
            await db.SaveChangesAsync(cancellationToken);
            return Problem("Authorization refused", $"Epic answered '{error ?? "no code"}'.");
        }

        var issuer = new Uri(session.Issuer);
        var configuration = await smart.DiscoverAsync(issuer, cancellationToken);
        var tokens = await smart.ExchangeCodeAsync(configuration.TokenEndpoint, code, protector.UnprotectVerifier(session.ProtectedVerifier), session.RedirectUri, null, cancellationToken);

        var protectedTokens = protector.Protect(tokens);
        var link = await db.EpicLinks.FindAsync([session.PatientId], cancellationToken);
        if (link is null)
        {
            link = EpicLink.Create(session.PatientId, tokens.EpicPatientId, issuer, protectedTokens, now);
            db.EpicLinks.Add(link);
        }
        else
        {
            link.Relink(tokens.EpicPatientId, issuer, protectedTokens, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(LinkView.From(link));
    }

    private static async Task<Results<Ok<SummaryView>, NotFound>> SyncAsync(Guid patientId, EpicSync sync, EpicIntegrationDb db, IOptions<EpicOptions> options, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await sync.SyncAsync(patientId, cancellationToken) is not { } result)
        {
            return TypedResults.NotFound();
        }

        var link = (await db.EpicLinks.FindAsync([patientId], cancellationToken))!;
        return TypedResults.Ok(SummaryView.From(result.Summary, result.Payload, link, options.Value.StaleAfter, clock.GetUtcNow()));
    }

    private static async Task<Results<Ok<SummaryView>, NotFound>> GetSummaryAsync(Guid patientId, EpicIntegrationDb db, IOptions<EpicOptions> options, TimeProvider clock, CancellationToken cancellationToken)
    {
        var summary = await db.EpicSummaries.FindAsync([patientId], cancellationToken);
        var link = await db.EpicLinks.FindAsync([patientId], cancellationToken);
        if (summary is null || link is null)
        {
            return TypedResults.NotFound();
        }

        var payload = JsonSerializer.Deserialize<FhirSummary>(summary.Payload, EpicSync.PayloadJson)!;
        return TypedResults.Ok(SummaryView.From(summary, payload, link, options.Value.StaleAfter, clock.GetUtcNow()));
    }

    private static ProblemHttpResult Problem(string title, string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: title, detail: detail);
}
