using System.ComponentModel.DataAnnotations;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>Configuration section <c>Epic</c>. The client id is public (PKCE public client); there is no secret to keep.</summary>
public sealed class EpicOptions
{
    [Required]
    public string ClientId { get; set; } = "";

    /// <summary>Must match the registered redirect URI character for character; Epic compares the exact string.</summary>
    [Required]
    public string RedirectUri { get; set; } = "";

    public string Scopes { get; set; } = "openid fhirUser offline_access patient/Patient.read patient/Condition.read patient/MedicationRequest.read patient/Observation.read patient/AllergyIntolerance.read";

    public TimeSpan StaleAfter { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Base delay between retries of a failed Epic call (exponential with jitter). Tests shorten it.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    public PollingOptions Polling { get; set; } = new();

    public sealed class PollingOptions
    {
        public bool Enabled { get; set; } = true;

        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);
    }
}
