using Craft.AspNetCore.Errors;
using Craft.Core.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Craft.AspNetCore.Results;

public static class ResultHttpExtensions
{
    // Protect authorization boundaries and keep infrastructure failures opaque.
    private static readonly ErrorKind[] _precedence =
    [
        ErrorKind.Failure, ErrorKind.Unavailable, ErrorKind.Timeout, ErrorKind.Unauthorized,
        ErrorKind.Forbidden, ErrorKind.Conflict, ErrorKind.NotFound, ErrorKind.Validation
    ];

    extension(Result result)
    {
        public Microsoft.AspNetCore.Http.IResult ToHttpResult()
        {
            ArgumentNullException.ThrowIfNull(result);

            return result.IsSuccess ? TypedResults.NoContent() : new ProblemResponse(CreateProblem(result));
        }

        public ActionResult ToActionResult()
        {
            ArgumentNullException.ThrowIfNull(result);

            return result.IsSuccess ? new NoContentResult() : new ProblemResponse(CreateProblem(result));
        }
    }

    extension<T>(Result<T> result)
    {
        public Microsoft.AspNetCore.Http.IResult ToHttpResult()
        {
            ArgumentNullException.ThrowIfNull(result);

            if (result.IsFailure)
                return new ProblemResponse(CreateProblem(result));

            // JsonHttpResult omits the body for a null value; a successful nullable result carries JSON null.
            return result.Value is null
                ? TypedResults.Text("null", "application/json", statusCode: StatusCodes.Status200OK)
                : TypedResults.Json(result.Value, statusCode: StatusCodes.Status200OK);
        }

        public ActionResult<T> ToActionResult()
        {
            ArgumentNullException.ThrowIfNull(result);

            return result.IsSuccess ? new JsonResult(result.Value) { StatusCode = StatusCodes.Status200OK }
                : new ProblemResponse(CreateProblem(result));
        }
    }

    private static ProblemDetails CreateProblem(Craft.Core.Results.IResult result)
    {
        ErrorKind kind = _precedence.First(candidate => result.Errors.Any(error => error.Kind == candidate));
        Error[] errors = result.Errors.Where(error => error.Kind == kind).ToArray();

        int status = kind switch
        {
            ErrorKind.Validation => StatusCodes.Status400BadRequest,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            ErrorKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
            ErrorKind.Timeout => StatusCodes.Status504GatewayTimeout,
            _ => StatusCodes.Status500InternalServerError
        };

        ProblemDetails problem = kind == ErrorKind.Validation
            ? new HttpValidationProblemDetails(errors.GroupBy(error => error.Target ?? string.Empty)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray()))
            : new ProblemDetails();
        problem.Status = status;
        problem.Title = status >= 500 ? "An unexpected error occurred." : ReasonPhrases.GetReasonPhrase(status);

        // Codes describe expected application failures, never internal diagnostics or losing error kinds.
        if (status < 500)
            problem.Extensions["errorCodes"] = errors.Select(error => error.Code).Distinct().ToArray();

        return problem;
    }
}
