using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CareLoop.Platform;

/// <summary>Maps business-rule and unique-key conflicts to 409 ProblemDetails. The database message is never echoed.</summary>
internal sealed class ConflictExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        (string Code, string Detail)? conflict = exception switch
        {
            DomainRuleViolation rule => (rule.Code, rule.Message),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                ("duplicate", "A record with the same unique identifier already exists."),
            _ => null,
        };
        if (conflict is not { } c)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict",
                Detail = c.Detail,
                Extensions = { ["code"] = c.Code },
            },
        });
    }
}
