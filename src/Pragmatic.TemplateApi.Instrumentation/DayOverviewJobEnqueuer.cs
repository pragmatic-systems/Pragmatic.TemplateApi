using Hangfire;
using Pragmatic.TemplateApi.Core.Services;

namespace Pragmatic.TemplateApi.Instrumentation;

public sealed class DayOverviewJobEnqueuer(IBackgroundJobClient backgroundJobClient)
    : IDayOverviewJobEnqueuer
{
    public Task EnqueueAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken)
    {
        backgroundJobClient.Enqueue<DayOverviewJobHandler>(handler => handler.Generate(userId, dayKey, taskListHash));
        return Task.CompletedTask;
    }
}
