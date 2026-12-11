namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>
/// Configuration section <c>CdsHooks</c>. With no trusted client or no public base URL every call is refused, so the
/// endpoint is closed until it is configured on purpose.
/// </summary>
public sealed class CdsHooksOptions
{
    /// <summary>The URL the EHR calls, without <c>/cds-services</c>; the JWT <c>aud</c> must be built from it.</summary>
    public string PublicBaseUrl { get; set; } = "";

    /// <summary>EHRs allowed to call, each with the one JWKS URL its signing keys may come from.</summary>
    public List<TrustedClient> TrustedClients { get; set; } = [];

    /// <summary>FHIR servers this service may read from when prefetch is missing. Anything else gets 412, never a request.</summary>
    public List<string> AllowedFhirServers { get; set; } = [];

    /// <summary>The SMART app launch URL a card links to; no link when empty.</summary>
    public string SmartLaunchUrl { get; set; } = "";

    /// <summary>Base URL of the Hermes SNOMED CT server; empty means root codes and ICD-10 only.</summary>
    public string HermesUrl { get; set; } = "";

    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromMinutes(1);

    public sealed class TrustedClient
    {
        public string Issuer { get; set; } = "";

        public string JwksUrl { get; set; } = "";
    }
}
