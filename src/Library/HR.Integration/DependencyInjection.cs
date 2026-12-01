using HR.Integration.Ai;
using HR.Integration.Email;
using HR.Integration.Reporting;
using Microsoft.Extensions.DependencyInjection;

namespace HR.Integration
{
    // Services that talk to the outside world (files, export formats, e-mail, AI).
    public static class DependencyInjection
    {
        public static IServiceCollection AddHrIntegration(this IServiceCollection services)
        {
            services.AddSingleton<ICsvWriter, CsvWriter>();
            return services;
        }

        // SMTP e-mail. The settings come from the "Smtp" section of appsettings.json.
        public static IServiceCollection AddHrEmail(this IServiceCollection services, SmtpSettings settings)
        {
            services.AddSingleton(settings);
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
            return services;
        }

        // AI Recruitment Assistant (Gemini or Claude). Settings come from the "Ai" section / AI settings page.
        public static IServiceCollection AddHrAi(this IServiceCollection services, AiSettings settings)
        {
            services.AddSingleton(settings);
            services.AddSingleton<IAiClient, AiClientRouter>();
            return services;
        }
    }
}
