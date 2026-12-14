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

    /// <summary>SMART Backend Services (no sign-in). Null unless <c>Epic:Backend:ClientId</c> is set.</summary>
    public BackendOptions? Backend { get; set; }

    /// <summary>
    /// The backend app's non-production client id and its EC P-384 signing key. The key comes from a file outside the
    /// repository (user-secrets locally, the Key Vault CSI mount on AKS); only the public half is published, at <see cref="JwksUrl"/>.
    /// </summary>
    public sealed class BackendOptions
    {
        public string ClientId { get; set; } = "";

        public string TokenUrl { get; set; } = "https://fhir.epic.com/interconnect-fhir-oauth/oauth2/token";

        public string FhirBaseUrl { get; set; } = "https://fhir.epic.com/interconnect-fhir-oauth/api/FHIR/R4/";

        /// <summary>Epic accepts ES384 only when the JWT header names the JWK Set URL (<c>jku</c>) registered with the app.</summary>
        public string JwksUrl { get; set; } = "";

        public string KeyId { get; set; } = "";

        public string PrivateKeyPath { get; set; } = "";

        /// <summary>The key itself instead of a path; tests use it.</summary>
        public string PrivateKeyPem { get; set; } = "";
    }

    public sealed class PollingOptions
    {
        public bool Enabled { get; set; } = true;

        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);
    }
}
