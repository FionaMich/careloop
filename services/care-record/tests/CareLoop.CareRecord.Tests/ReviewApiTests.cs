using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CareLoop.CareRecord.Tests;

/// <summary>
/// The review endpoints with EHRbase not configured (the fixture sets no Ehrbase:BaseUrl), so every
/// path that would reach EHRbase must answer 503 and every rule checked before it must still hold.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class ReviewApiTests(IntegrationFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> RegisterAsync(HttpClient client, DateTimeOffset? deceasedAt = null)
    {
        var mrn = $"SYN-R{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        var response = await client.PostAsJsonAsync("/v1/patients",
            new { mrn, givenName = "Test", familyName = "Review", birthDate = "1958-02-03", sex = "Female", deceasedAt }, Json, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Json, Ct)).GetProperty("id").GetGuid();
    }

    private static object Reading(int systolic = 138, int diastolic = 86) => new { systolic, diastolic, measuredAt = DateTimeOffset.UtcNow.AddMinutes(-5) };

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_OEHR_001_an_impossible_reading_is_a_validation_problem_naming_the_field()
    {
        var client = fixture.App.CreateClient();
        var id = await RegisterAsync(client);

        var response = await client.PostAsJsonAsync($"/v1/patients/{id}/reviews/blood-pressure", Reading(systolic: 90, diastolic: 120), Json, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json, Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("diastolic", out _));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_OEHR_002_a_review_for_a_deceased_patient_is_refused_with_a_409_problem()
    {
        var client = fixture.App.CreateClient();
        var id = await RegisterAsync(client, DateTimeOffset.UtcNow.AddDays(-3));

        var response = await client.PostAsJsonAsync($"/v1/patients/{id}/reviews/blood-pressure", Reading(), Json, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("patient-deceased", (await response.Content.ReadFromJsonAsync<JsonElement>(Json, Ct)).GetProperty("code").GetString());
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_OEHR_003_with_ehrbase_unavailable_a_review_answers_503_and_says_nothing_was_saved()
    {
        var client = fixture.App.CreateClient();
        var id = await RegisterAsync(client);

        var post = await client.PostAsJsonAsync($"/v1/patients/{id}/reviews/blood-pressure", Reading(), Json, Ct);
        var get = await client.GetAsync($"/v1/patients/{id}/reviews/blood-pressure", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, post.StatusCode);
        Assert.Contains("Nothing was saved", await post.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, get.StatusCode);
        // The systolic value as a number on its own: inside a GUID, a decimal or a duration it is a coincidence, not a leak.
        Assert.DoesNotContain(fixture.ExportedLogs, line => Regex.IsMatch(line, "(?<![0-9A-Fa-f.])138(?![0-9A-Fa-f.]|ms)"));
    }

    [Fact]
    public async Task A_review_for_an_unknown_patient_is_not_found()
    {
        var client = fixture.App.CreateClient();

        var response = await client.PostAsJsonAsync($"/v1/patients/{Guid.NewGuid()}/reviews/blood-pressure", Reading(), Json, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
