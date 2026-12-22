using Microsoft.AspNetCore.Mvc;

namespace Craft.AspNetCore.Errors;

/// <summary>
/// Opt-in exception classification for trusted integrations. Return null for an unrecognized exception.
/// Implementations are singleton, thread-safe and must not expose diagnostic data.
/// </summary>
public interface ICraftExceptionMapper
{
    ProblemDetails? Map(Exception exception);
}
