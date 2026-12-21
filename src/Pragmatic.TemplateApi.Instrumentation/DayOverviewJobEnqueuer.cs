using Hangfire;
using Pragmatic.TemplateApi.Core.Services;

namespace Pragmatic.TemplateApi.Instrumentation;

public sealed class DayOverviewJobEnqueuer : IDayOverviewJobEnqueuer
{
    public Task EnqueueAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken)
    {
        BackgroundJob.Enqueue<DayOverviewJobHandler>(handler => handler.Generate(userId, dayKey, taskListHash));
        return Task.CompletedTask;
    }
}
