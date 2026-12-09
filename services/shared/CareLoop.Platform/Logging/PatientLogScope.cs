using Microsoft.Extensions.Logging;

namespace CareLoop.Platform.Logging;

public static class PatientLogScope
{
    public const string Key = "patient_id";

    /// <summary>The only way patient context enters a log: the patient's id, never a name, MRN or date of birth.</summary>
    public static IDisposable? BeginPatientScope(this ILogger logger, Guid patientId) =>
        logger.BeginScope(new Dictionary<string, object> { [Key] = patientId });
}
