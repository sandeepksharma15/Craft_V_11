using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Craft.AspNetCore.Errors;

internal sealed class ProblemResponse(ProblemDetails problem) : ActionResult, IResult
{
    public override Task ExecuteResultAsync(ActionContext context)
        => ExecuteAsync(context.HttpContext);

    public Task ExecuteAsync(HttpContext httpContext)
        => WriteAsync(httpContext, problem, httpContext.RequestAborted);

    internal static Task WriteAsync(HttpContext httpContext, ProblemDetails problem, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = problem.Status!.Value;
        httpContext.Response.Headers.CacheControl = "no-store";
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        return httpContext.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null,
            contentType: "application/problem+json", cancellationToken: cancellationToken);
    }
}
