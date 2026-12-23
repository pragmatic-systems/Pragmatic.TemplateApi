using Hangfire;
using Microsoft.Extensions.Configuration;
using Pragmatic.TemplateApi.Core.Options;
using Pragmatic.TemplateApi.Instrumentation;

namespace Pragmatic.TemplateApi.Worker;

public static class ConfigurationExtensions
{
    private static readonly string[] optionsAction = new[]
            {
                "default",
                "jobs",
            };

    public static IServiceCollection WithHangfireServer(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHostedService<BackgroundJobActivatorService>();

        // Configure options for injecting seperatly to hangfire bootstrap
        services.Configure<HangfireOptions>(configuration.GetSection(HangfireOptions.SectionName));
        services.AddOptions<HangfireOptions>()
            .Validate(options =>
                options.MaxAttempts > 0 &&
                options.WorkerCount > 0 &&
                options.SchedulePollingIntervalSeconds > 0 &&
                options.DelaySecondsMapped is { Length: > 0 },
                "Hangfire requires MaxAttempts, WorkerCount, and SchedulePollingIntervalSeconds to be positive and DelaySeconds to be non-empty.")
            .ValidateOnStart();

        services.AddHangfireServer(options =>
        {
            // Bind direct to config inside hangfire setup to piggy back on lazy load - Test config injected post launch.
            var hangfire = configuration.GetSection(HangfireOptions.SectionName).Get<HangfireOptions>() ?? new HangfireOptions();

            GlobalJobFilters.Filters.Add(new AutomaticRetryAttribute
            {
                Attempts = hangfire.MaxAttempts,
                DelaysInSeconds = hangfire.DelaySecondsMapped
            });

            GlobalJobFilters.Filters.Add(new HangfireJobMetricsFilter());

            options.Queues = optionsAction;
            options.WorkerCount = hangfire.WorkerCount;
            options.SchedulePollingInterval = TimeSpan.FromSeconds(hangfire.SchedulePollingIntervalSeconds);
        });

        return services;
    }
}
