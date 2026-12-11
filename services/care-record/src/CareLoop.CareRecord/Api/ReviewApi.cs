using CareLoop.CareRecord.Domain;
using CareLoop.CareRecord.Infrastructure;
using CareLoop.Platform.Logging;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareRecord.Api;

/// <summary>The structured chronic-care review, stored as openEHR compositions in EHRbase.</summary>
public static class ReviewApi
{
    public static RouteGroupBuilder MapReviewApi(this RouteGroupBuilder patients)
    {
        var reviews = patients.MapGroup("/{id:guid}/reviews/blood-pressure").WithTags("Reviews");
        reviews.MapPost("/", Record);
        reviews.MapGet("/", Latest);
        return patients;
    }

    private static async Task<Results<Created<StoredReviewResponse>, NotFound, ValidationProblem, ProblemHttpResult>> Record(
        Guid id, BloodPressureReviewRequest request, CareRecordDb db, EhrbaseClient ehrbase, Microsoft.Extensions.Options.IOptions<EhrbaseOptions> options,
        TimeProvider clock, ILogger<EhrbaseClient> logger, CancellationToken ct)
    {
        if (!BloodPressureReview.TryCreate(request.Systolic, request.Diastolic, request.MeasuredAt, clock.GetUtcNow(), out var review, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var patient = await db.Patients.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.DeceasedAt }).SingleOrDefaultAsync(ct);
        if (patient is null)
        {
            return TypedResults.NotFound();
        }

        if (patient.DeceasedAt is not null)
        {
            // EC-OEHR-002: the platform turns this into the same 409 "patient-deceased" problem as enrolments and medicines.
            throw new CareLoop.Platform.DomainRuleViolation("patient-deceased", "The patient is recorded as deceased; new reviews are not recorded.");
        }

        using var scope = logger.BeginPatientScope(id);
        try
        {
            var ehrId = await ehrbase.GetOrCreateEhrAsync(id, ct);
            var uid = await ehrbase.CommitAsync(ehrId, review.ToFlat(options.Value.Territory), ct);
            logger.LogInformation("Blood pressure review stored in EHRbase");
            return TypedResults.Created($"/v1/patients/{id}/reviews/blood-pressure",
                new StoredReviewResponse(uid, review.MeasuredAt, review.Systolic, review.Diastolic));
        }
        catch (EhrbaseUnavailableException e)
        {
            logger.LogWarning("Blood pressure review not stored: {Reason}", e.Message);
            return Unavailable();
        }
    }

    private static async Task<Results<Ok<StoredReviewResponse[]>, NotFound, ProblemHttpResult>> Latest(
        Guid id, CareRecordDb db, EhrbaseClient ehrbase, ILogger<EhrbaseClient> logger, CancellationToken ct)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == id, ct))
        {
            return TypedResults.NotFound();
        }

        try
        {
            var ehrId = await ehrbase.FindEhrAsync(id, ct);
            var rows = ehrId is null ? [] : await ehrbase.LatestBloodPressuresAsync(ehrId, ct);
            return TypedResults.Ok(rows.Select(r => new StoredReviewResponse(r.CompositionUid, r.MeasuredAt, (int)r.Systolic, (int)r.Diastolic)).ToArray());
        }
        catch (EhrbaseUnavailableException e)
        {
            using var scope = logger.BeginPatientScope(id);
            logger.LogWarning("Blood pressure reviews not read: {Reason}", e.Message);
            return Unavailable();
        }
    }

    private static ProblemHttpResult Unavailable() =>
        TypedResults.Problem("The clinical record store is not available. Nothing was saved; try again shortly.", statusCode: StatusCodes.Status503ServiceUnavailable);
}

public sealed record BloodPressureReviewRequest(int? Systolic, int? Diastolic, DateTimeOffset? MeasuredAt);

public sealed record StoredReviewResponse(string CompositionUid, DateTimeOffset MeasuredAt, int Systolic, int Diastolic);
