using Craft.Emails;
using Craft.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class EmailJobRegistration
{
    extension<TContext>(JobRegistrationBuilder<TContext> jobs) where TContext : DbContext
    {
        public JobRegistrationBuilder<TContext> AddEmailDelivery()
            => jobs.Add<EmailDeliveryJob, MailRequest>("email.send.v1");
    }

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftEmailQueue<TContext>() where TContext : DbContext
        {
            ArgumentNullException.ThrowIfNull(services);
            services.TryAddScoped<IEmailQueue<TContext>, EmailQueue<TContext>>();
            return services;
        }
    }
}
