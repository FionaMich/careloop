namespace CareLoop.Platform.Logging;

/// <summary>
/// The synthetic canary patient. Seeded into every environment; if any of these values reaches a log,
/// trace, queue message or cache key, patient data is leaking. The scrubber removes them from logs and
/// the canary tests fail if they ever reach a sink.
/// </summary>
public static class Canary
{
    public const string GivenName = "Canary";
    public const string FamilyName = "Kipchoge";
    public const string Email = "canary@careloop.invalid";
    public const string Mrn = "CANARY-0001";

    public static readonly IReadOnlyList<string> Values = [$"{GivenName} {FamilyName}", FamilyName, Email, Mrn];
}
