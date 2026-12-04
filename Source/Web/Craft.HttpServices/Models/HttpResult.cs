using Craft.Core.Results;

namespace Craft.HttpServices.Models;

public sealed record HttpResult(Result Outcome, HttpResponseInfo Response);

public sealed record HttpResult<T>(Result<T> Outcome, HttpResponseInfo Response)
{
    public HttpResult<TResult> Map<TResult>(Func<T, TResult> map)
        => new(Outcome.Map(map), Response);
}
