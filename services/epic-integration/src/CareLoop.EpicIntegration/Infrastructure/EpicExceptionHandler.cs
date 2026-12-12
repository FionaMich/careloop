using Microsoft.AspNetCore.Diagnostics;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>Maps Epic and SMART failures to ProblemDetails. Epic's own messages and bodies are never echoed.</summary>
internal sealed class EpicExceptionHandler(IProblemDetailsService problemDetails, ILogger<EpicExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        (int Status, string Title, string Detail)? problem = exception switch
        {
            EpicUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Epic unavailable", "Epic did not answer. The last synced summary, if any, is still readable and marked stale."),
            EpicUnauthorizedException => (StatusCodes.Status401Unauthorized, "Epic sign-in expired", "The Epic access token was refused and could not be refreshed. Start the SMART launch again."),
            EpicReadException => (StatusCodes.Status502BadGateway, "Epic read failed", "Epic answered without the requested resource."),
            SmartException => (StatusCodes.Status400BadRequest, "SMART authorization failed", "The authorization server refused the request."),
            _ => null,
        };
        if (problem is not { } p)
        {
            return false;
        }

        // The reason is CareLoop's own wording (a status code or a missing field), never Epic's body, a code or a token.
        logger.LogWarning("{Title}: {Reason}", p.Title, exception.Message);

        httpContext.Response.StatusCode = p.Status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Status = p.Status, Title = p.Title, Detail = p.Detail },
        });
    }
}
