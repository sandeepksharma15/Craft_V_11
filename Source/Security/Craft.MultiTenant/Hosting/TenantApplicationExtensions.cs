using Craft.MultiTenant;
using Microsoft.AspNetCore.Builder;

namespace Microsoft.AspNetCore.Builder;

public static class TenantApplicationExtensions
{
    extension(IApplicationBuilder app)
    {
        public IApplicationBuilder UseCraftMultiTenant<TKey>() where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(app);

            return app.UseMiddleware<TenantMiddleware<TKey>>();
        }

        public IApplicationBuilder UseCraftMultiTenant()
            => app.UseCraftMultiTenant<KeyType>();
    }

    extension<TBuilder>(TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        public TBuilder RequireTenant()
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.Add(endpoint => endpoint.Metadata.Add(new RequireTenantAttribute()));

            return builder;
        }
    }
}
