namespace Craft.AspNetCore.Logging;

public sealed class RequestLoggingOptions
{
    public const string CorrelationHeaderName = "X-Correlation-ID";

    public bool EmitCorrelationHeader { get; set; } = true;

    public bool IncludeRouteTemplate { get; set; } = true;

    public bool LogSuccessfulRequests { get; set; } = true;
}
