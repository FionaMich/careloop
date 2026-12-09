namespace CareLoop.Platform;

/// <summary>
/// The chiseled runtime image has no shell or curl, so the container HEALTHCHECK runs the service binary
/// with <c>--health-probe</c>, which calls the live endpoint and exits 0 or 1 without starting the host.
/// </summary>
public static class HealthProbe
{
    public const string Argument = "--health-probe";

    public static async Task<int?> RunIfRequestedAsync(string[] args)
    {
        if (!args.Contains(Argument))
        {
            return null;
        }

        var port = (Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080").Split(';')[0];
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            using var response = await http.GetAsync($"http://localhost:{port}/health/live");
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception)
        {
            return 1;
        }
    }
}
