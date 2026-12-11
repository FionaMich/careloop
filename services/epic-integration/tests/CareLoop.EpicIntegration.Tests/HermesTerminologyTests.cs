using System.Net;
using System.Text;
using CareLoop.EpicIntegration.Infrastructure;
using Microsoft.Extensions.Caching.Memory;

namespace CareLoop.EpicIntegration.Tests;

/// <summary>The Hermes client against a fake handler: the real server needs a licensed SNOMED CT release.</summary>
public sealed class HermesTerminologyTests
{
    [Theory]
    [InlineData("{\"subsumedBy\":true}", true)]
    [InlineData("{\"subsumedBy\":false}", false)]
    public async Task reads_the_subsumed_by_answer(string body, bool expected)
    {
        var hermes = new HermesHandler(HttpStatusCode.OK, body);

        Assert.Equal(expected, await Client(hermes).IsAAsync("59621000", "38341003", TestContext.Current.CancellationToken));
        Assert.Equal("/v1/snomed/concepts/59621000/subsumed-by/38341003", hermes.Paths.Single());
    }

    [Fact]
    public async Task an_unknown_concept_is_not_a_match()
    {
        Assert.False(await Client(new HermesHandler(HttpStatusCode.NotFound, "")).IsAAsync("1234567", "38341003", TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Category", "EdgeCase")]
    public async Task EC_CDS_004_a_failing_terminology_server_answers_unknown_not_false()
    {
        Assert.Null(await Client(new HermesHandler(HttpStatusCode.InternalServerError, "")).IsAAsync("59621000", "38341003", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("59621000/../../admin")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("12")]
    public async Task a_code_that_is_not_a_snomed_identifier_never_reaches_the_server(string code)
    {
        var hermes = new HermesHandler(HttpStatusCode.OK, "{\"subsumedBy\":true}");

        Assert.False(await Client(hermes).IsAAsync(code, "38341003", TestContext.Current.CancellationToken));
        Assert.Empty(hermes.Paths);
    }

    [Fact]
    public async Task answers_are_cached()
    {
        var hermes = new HermesHandler(HttpStatusCode.OK, "{\"subsumedBy\":true}");
        var client = Client(hermes);

        await client.IsAAsync("59621000", "38341003", TestContext.Current.CancellationToken);
        await client.IsAAsync("59621000", "38341003", TestContext.Current.CancellationToken);

        Assert.Single(hermes.Paths);
    }

    private static HermesTerminology Client(HermesHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://hermes.synthetic.test/") }, new MemoryCache(new MemoryCacheOptions()));

    private sealed class HermesHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
