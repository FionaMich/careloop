namespace CareLoop.CareRecord.Infrastructure;

/// <summary>Uploads the openEHR template once EHRbase answers; retries quietly while it starts.</summary>
public sealed class TemplateUploader(IServiceScopeFactory scopes, ILogger<TemplateUploader> logger) : BackgroundService
{
    public static readonly string TemplatePath = Path.Combine(AppContext.BaseDirectory, "OpenEhr", "blood_pressure.opt");
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await using var opt = File.OpenRead(TemplatePath);
                await scope.ServiceProvider.GetRequiredService<EhrbaseClient>().UploadTemplateAsync(opt, stoppingToken);
                logger.LogInformation("openEHR template is in EHRbase");
                return;
            }
            catch (EhrbaseUnavailableException e)
            {
                logger.LogWarning("openEHR template not uploaded yet: {Reason}", e.Message);
            }

            await Task.Delay(RetryEvery, stoppingToken);
        }
    }
}
