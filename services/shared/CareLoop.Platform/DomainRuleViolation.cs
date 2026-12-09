namespace CareLoop.Platform;

/// <summary>A request that is well formed but breaks a business rule. The API answers 409 with <see cref="Code"/>.</summary>
public sealed class DomainRuleViolation(string code, string detail) : Exception(detail)
{
    public string Code { get; } = code;
}
