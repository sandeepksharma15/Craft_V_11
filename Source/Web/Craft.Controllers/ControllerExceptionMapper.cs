using Craft.AspNetCore.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Craft.Controllers;

internal sealed class ControllerExceptionMapper : ICraftExceptionMapper
{
    public ProblemDetails? Map(Exception exception)
        => exception is DbUpdateConcurrencyException
            ? new ProblemDetails
            {
                Status = StatusCodes.Status412PreconditionFailed,
                Title = "The entity changed while the request was being processed."
            }
            : null;
}
