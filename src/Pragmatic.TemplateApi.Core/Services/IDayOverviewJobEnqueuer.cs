namespace Pragmatic.TemplateApi.Core.Services;

/// <summary>
/// Enqueues day-overview generation as a background job.
/// Implemented in the Instrumentation layer so Core stays free of Hangfire.
/// </summary>
public interface IDayOverviewJobEnqueuer
{
    Task EnqueueAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken);
}
