using Craft.Emails;

namespace Microsoft.Extensions.DependencyInjection;

public static class EmailRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftEmails<TProvider>() where TProvider : class, IEmailProvider
        {
            ArgumentNullException.ThrowIfNull(services);

            if (services.Any(descriptor => descriptor.ServiceType == typeof(IMailService)
                || descriptor.ServiceType == typeof(IEmailProvider)))
                throw new InvalidOperationException("Register one Craft email provider per host; use a scoped provider for application routing.");

            services.AddScoped<IEmailProvider, TProvider>();
            services.AddScoped<IMailService, MailService>();
            return services;
        }

        public IServiceCollection AddCraftSmtpEmails(Action<SmtpEmailOptions>? configure = null)
        {
            services.AddCraftEmails<SmtpEmailProvider>();
            services.AddOptions<SmtpEmailOptions>()
                .Validate(options => options.IsValid(), "Invalid SMTP host, sender, TLS, credentials or timeout settings.")
                .ValidateOnStart();

            if (configure is not null)
                services.Configure(configure);

            return services;
        }
    }
}
