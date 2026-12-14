using Microsoft.AspNetCore.Diagnostics;

namespace LateNot.Api;

/// <summary>Reports malformed requests (bad JSON, unparsable values) as 4xx instead of 500.</summary>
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
