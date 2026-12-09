using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CareLoop.Assistant.Models;

/// <summary>Degraded, not unhealthy: the service serves conversations and history; only new answers need the provider.</summary>
public sealed class ModelHealthCheck(IModelGateway gateway) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(gateway.IsConfigured ? HealthCheckResult.Healthy("provider configured") : HealthCheckResult.Degraded("no model provider: chat answers 503"));
}
