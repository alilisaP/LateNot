using Microsoft.AspNetCore.Diagnostics;

namespace LateNot.Api;

/// <summary>
/// Malformed requests (bad JSON, unparsable route/query values) raise <see cref="BadHttpRequestException"/>.
/// Without this, the global exception handler reports them as 500; they are the caller's mistake, so keep the 4xx.
/// </summary>
internal sealed class BadRequestExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not BadHttpRequestException bad) return false;

        context.Response.StatusCode = bad.StatusCode;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = { Title = "The request could not be read.", Status = bad.StatusCode },
        });
    }
}
