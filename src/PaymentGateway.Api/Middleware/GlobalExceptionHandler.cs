using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

using PaymentGateway.Api.Exceptions;

namespace PaymentGateway.Api.Middleware;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, detail) = exception switch
        {
            AcquiringBankUnavailableException => (
                StatusCodes.Status502BadGateway,
                "Acquiring bank unavailable",
                "The acquiring bank could not process the request at this time."),
            _ => (
                StatusCodes.Status500InternalServerError,
                "An unexpected error occurred",
                "Please contact support with the X-Correlation-ID header.")
        };

        if (statusCode == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception while processing request.");
        }
        else
        {
            logger.LogWarning(exception, "Upstream dependency failure: {Message}", exception.Message);
        }

        httpContext.Response.StatusCode = statusCode;

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail
        };

        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }
}