using System.Net;
using System.Text;
using System.Text.Json;
using CareLoop.CareRecord.Domain;
using CareLoop.CareRecord.Infrastructure;
using Microsoft.Extensions.Options;

namespace CareLoop.CareRecord.Tests.Domain;

public sealed class OpenEhrReviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ruth = Guid.Parse("01900000-0000-7000-8000-000000000001");

    [Theory]
    [Trait("Category", "EdgeCase")]
    [InlineData(40, 30, "systolic")]
    [InlineData(400, 80, "systolic")]
    [InlineData(120, 10, "diastolic")]
    [InlineData(120, 250, "diastolic")]
    [InlineData(90, 90, "diastolic")]
    [InlineData(80, 120, "diastolic")]
    [InlineData(null, 80, "systolic")]
    public void EC_OEHR_001_refuses_a_reading_no_cuff_can_produce(int? systolic, int? diastolic, string field)
    {
        Assert.False(BloodPressureReview.TryCreate(systolic, diastolic, Now, Now, out var review, out var errors));
        Assert.Null(review);
        Assert.Contains(field, errors.Keys);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public void EC_OEHR_001_refuses_a_reading_taken_in_the_future_or_with_no_time()
    {
        Assert.False(BloodPressureReview.TryCreate(130, 85, Now.AddHours(1), Now, out _, out var future));
        Assert.Contains("measuredAt", future.Keys);
        Assert.False(BloodPressureReview.TryCreate(130, 85, null, Now, out _, out var missing));
        Assert.Contains("measuredAt", missing.Keys);
    }

    [Fact]
    public void A_valid_reading_becomes_the_flat_composition_the_template_expects()
    {
        Assert.True(BloodPressureReview.TryCreate(148, 92, Now.AddMinutes(-10), Now, out var review, out _));

        var flat = review.ToFlat("US");

        Assert.Equal(148, flat["blood_pressure/blood_pressure/any_event:0/systolic|magnitude"]);
        Assert.Equal(92, flat["blood_pressure/blood_pressure/any_event:0/diastolic|magnitude"]);
        Assert.Equal("mm[Hg]", flat["blood_pressure/blood_pressure/any_event:0/systolic|unit"]);
        Assert.Equal("2026-12-11T14:50:00.0000000+00:00", flat["blood_pressure/blood_pressure/any_event:0/time"]);
        Assert.Equal("US", flat["ctx/territory"]);
        Assert.All(flat.Keys, key => Assert.True(key.StartsWith("ctx/", StringComparison.Ordinal) || key.StartsWith("blood_pressure/", StringComparison.Ordinal), key));
    }

    [Fact]
    public async Task The_first_review_creates_an_ehr_whose_subject_is_the_careloop_id_only()
    {
        var ehrbase = new FakeEhrbase();
        ehrbase.On(HttpMethod.Get, "ehr?", HttpStatusCode.NotFound);
        ehrbase.On(HttpMethod.Post, "ehr", HttpStatusCode.Created, """{"ehr_id":{"value":"ehr-1"}}""");

        var id = await Client(ehrbase).GetOrCreateEhrAsync(Ruth, TestContext.Current.CancellationToken);

        Assert.Equal("ehr-1", id);
        var create = ehrbase.Requests.Single(r => r.Method == HttpMethod.Post);
        Assert.Contains(Ruth.ToString(), create.Body);
        Assert.Contains("\"namespace\":\"careloop\"", create.Body);
        Assert.Equal($"ehr?subject_id={Ruth}&subject_namespace=careloop", ehrbase.Requests[0].PathAndQuery);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_OEHR_004_two_first_reviews_racing_settle_on_the_one_ehr_ehrbase_kept()
    {
        var ehrbase = new FakeEhrbase();
        ehrbase.On(HttpMethod.Get, "ehr?", HttpStatusCode.NotFound, then: (HttpStatusCode.OK, """{"ehr_id":{"value":"ehr-kept"}}"""));
        ehrbase.On(HttpMethod.Post, "ehr", HttpStatusCode.Conflict);

        Assert.Equal("ehr-kept", await Client(ehrbase).GetOrCreateEhrAsync(Ruth, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_commit_names_the_template_and_flat_format_and_returns_the_version_uid()
    {
        var ehrbase = new FakeEhrbase();
        ehrbase.On(HttpMethod.Post, "ehr/ehr-1/composition", HttpStatusCode.Created, etag: "\"8e1c::careloop::1\"");
        Assert.True(BloodPressureReview.TryCreate(130, 80, Now, Now, out var review, out _));

        var uid = await Client(ehrbase).CommitAsync("ehr-1", review.ToFlat("US"), TestContext.Current.CancellationToken);

        Assert.Equal("8e1c::careloop::1", uid);
        Assert.Equal("ehr/ehr-1/composition?templateId=Blood%20Pressure&format=FLAT", ehrbase.Requests[0].PathAndQuery);
    }

    [Fact]
    public async Task The_query_passes_the_ehr_id_as_a_parameter_and_reads_each_row()
    {
        var ehrbase = new FakeEhrbase();
        ehrbase.On(HttpMethod.Post, "query/aql", HttpStatusCode.OK,
            """{"rows":[["uid-2","2026-12-11T14:00:00Z",151.0,95.0],["uid-1","2026-12-10T14:00:00Z",138,88]]}""");

        var rows = await Client(ehrbase).LatestBloodPressuresAsync("ehr-1", TestContext.Current.CancellationToken);

        Assert.Equal([151m, 138m], rows.Select(r => r.Systolic));
        using var body = JsonDocument.Parse(ehrbase.Requests[0].Body);
        Assert.DoesNotContain("ehr-1", body.RootElement.GetProperty("q").GetString());
        Assert.Equal("ehr-1", body.RootElement.GetProperty("query_parameters").GetProperty("ehr_id").GetString());
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_OEHR_003_an_ehrbase_error_becomes_unavailable_without_echoing_the_body()
    {
        var ehrbase = new FakeEhrbase();
        ehrbase.On(HttpMethod.Post, "ehr/ehr-1/composition", HttpStatusCode.UnprocessableEntity, "systolic 148 does not match ...");
        Assert.True(BloodPressureReview.TryCreate(148, 92, Now, Now, out var review, out _));

        var error = await Assert.ThrowsAsync<EhrbaseUnavailableException>(() =>
            Client(ehrbase).CommitAsync("ehr-1", review.ToFlat("US"), TestContext.Current.CancellationToken));

        Assert.DoesNotContain("148", error.Message);
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_OEHR_003_an_unconfigured_ehrbase_is_unavailable_and_nothing_is_sent()
    {
        var ehrbase = new FakeEhrbase();
        var client = new EhrbaseClient(new HttpClient(ehrbase), Options.Create(new EhrbaseOptions()));

        await Assert.ThrowsAsync<EhrbaseUnavailableException>(() => client.FindEhrAsync(Ruth, TestContext.Current.CancellationToken));
        Assert.Empty(ehrbase.Requests);
    }

    [Fact]
    public async Task An_existing_template_counts_as_uploaded()
    {
        var ehrbase = new FakeEhrbase();
        ehrbase.On(HttpMethod.Post, "definition/template/adl1.4", HttpStatusCode.Conflict);

        await using var opt = File.OpenRead(TemplateUploader.TemplatePath);
        await Client(ehrbase).UploadTemplateAsync(opt, TestContext.Current.CancellationToken);

        Assert.Contains("<template_id>", ehrbase.Requests[0].Body);
    }

    private static EhrbaseClient Client(FakeEhrbase handler)
    {
        var options = new EhrbaseOptions { BaseUrl = "http://ehrbase.test/ehrbase/rest/openehr/v1", User = "careloop", Password = "local" };
        var http = new HttpClient(handler);
        EhrbaseClient.Configure(http, options);
        return new EhrbaseClient(http, Options.Create(options));
    }

    private sealed record Sent(HttpMethod Method, string PathAndQuery, string Body);

    private sealed class FakeEhrbase : HttpMessageHandler
    {
        private readonly List<(HttpMethod Method, string Prefix, Queue<(HttpStatusCode, string?)> Answers, string? ETag)> routes = [];

        public List<Sent> Requests { get; } = [];

        public void On(HttpMethod method, string prefix, HttpStatusCode status, string? body = null, (HttpStatusCode, string?)? then = null, string? etag = null)
        {
            var answers = new Queue<(HttpStatusCode, string?)>([(status, body)]);
            if (then is { } next)
            {
                answers.Enqueue(next);
            }

            routes.Add((method, prefix, answers, etag));
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            var path = request.RequestUri!.PathAndQuery[("/ehrbase/rest/openehr/v1/".Length)..];
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Sent(request.Method, path, body));

            var route = routes.First(r => r.Method == request.Method && (path == r.Prefix || path.StartsWith(r.Prefix, StringComparison.Ordinal)));
            var (status, text) = route.Answers.Count > 1 ? route.Answers.Dequeue() : route.Answers.Peek();
            var response = new HttpResponseMessage(status) { Content = new StringContent(text ?? "", Encoding.UTF8, "application/json") };
            if (route.ETag is { } tag)
            {
                response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(tag);
            }

            return response;
        }
    }
}
