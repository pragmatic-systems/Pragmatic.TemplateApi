using System.Collections.Concurrent;
using Hangfire;
using Hangfire.Server;
using Prometheus;

namespace Pragmatic.TemplateApi.Worker;

/// <summary>
/// Records background job attempt outcomes and durations into prometheus-net,
/// surfacing Hangfire queue health on the worker's existing /_system/metrics endpoint.
/// </summary>
public sealed class HangfireJobMetricsFilter : IServerFilter
{
    private static readonly Counter Attempts = Metrics.CreateCounter(
        "hangfire_job_attempts",
        "Total background job attempts by type and result (each retry counts as one attempt)",
        new[] { "job_type", "result" });

    private static readonly Histogram Duration = Metrics.CreateHistogram(
        "hangfire_job_duration_seconds",
        "Background job execution duration in seconds",
        new[] { "job_type" },
        new HistogramConfiguration
        {
            Buckets = new double[] { 1, 5, 15, 30, 60, 120, 300 },
        });

    // Start timestamps per job; JobId is shared between the performing and performed contexts.
    private static readonly ConcurrentDictionary<string, long> StartTimes = new();

    public void OnPerforming(PerformingContext context)
    {
        StartTimes[context.JobId] = Environment.TickCount64;
    }

    public void OnPerformed(PerformedContext context)
    {
        long startedAt;
        var elapsedSeconds = StartTimes.TryRemove(context.JobId, out startedAt)
            ? Math.Max(0, (Environment.TickCount64 - startedAt) / 1000d)
            : 0d;

        var jobType = context.Job?.Method?.Name ?? "unknown";
        var result = context.Exception is null ? "succeeded" : "failed";

        Attempts.WithLabels(jobType, result).Inc();
        Duration.WithLabels(jobType).Observe(elapsedSeconds);
    }
}
