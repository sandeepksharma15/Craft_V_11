using System.Globalization;
using Craft.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace Craft.AspNetCore.Errors;

internal sealed class CraftExceptionHandler(
    IEnumerable<ICraftExceptionMapper> mappers, ILogger<CraftExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (context.Response.HasStarted || (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested))
            return false;

        ProblemDetails? problem = null;

        foreach (ICraftExceptionMapper mapper in mappers)
        {
            problem = mapper.Map(exception);
            if (problem is not null)
                break;
        }

        if (problem is null && exception is CraftException craftException)
        {
            ExceptionInfo info = craftException.ToErrorInfo();
            int status = craftException.StatusCodeValue;

            problem = info.ValidationErrors is { Count: > 0 } validationErrors
                ? new HttpValidationProblemDetails(validationErrors.ToDictionary(entry => entry.Key, entry => entry.Value.ToArray()))
                : new ProblemDetails();
            problem.Status = status;
            problem.Title = ReasonPhrases.GetReasonPhrase(status);

            if (status < 500)
            {
                problem.Detail = info.Message;
                if (info.Errors is { Count: > 0 } errors && info.ValidationErrors is not { Count: > 0 })
                    problem.Extensions["messages"] = errors;

                if (info.RetryAfter is TimeSpan retryAfter)
                    context.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            }
        }

        if (problem?.Status is not (>= 400 and < 500))
        {
            problem = new ProblemDetails
            {
                Status = problem?.Status is >= 500 and <= 599 ? problem.Status : StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred."
            };
        }

        if (problem.Status >= 500)
            logger.LogError("Request failed with status {StatusCode}; correlation {CorrelationId}; exception type {ExceptionType}",
                problem.Status, context.TraceIdentifier, exception.GetType().Name);

        await ProblemResponse.WriteAsync(context, problem, cancellationToken);

        return true;
    }
}
