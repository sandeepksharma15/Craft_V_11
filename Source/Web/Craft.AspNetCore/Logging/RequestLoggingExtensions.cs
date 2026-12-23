using Craft.AspNetCore.Logging;

namespace Microsoft.AspNetCore.Builder;

public static class RequestLoggingExtensions
{
    private const string RegistrationKey = "Craft.AspNetCore.RequestLogging";

    extension(IApplicationBuilder app)
    {
        /// <summary>Place before exception handling, routing and other request middleware to correlate the full pipeline.</summary>
        public IApplicationBuilder UseCraftRequestLogging()
        {
            ArgumentNullException.ThrowIfNull(app);

            if (app.Properties.ContainsKey(RegistrationKey))
                return app;

            app.Properties[RegistrationKey] = true;
            return app.UseMiddleware<RequestLoggingMiddleware>();
        }
    }
}
