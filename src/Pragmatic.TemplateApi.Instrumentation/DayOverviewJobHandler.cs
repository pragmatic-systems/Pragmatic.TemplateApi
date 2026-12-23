using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pragmatic.TemplateApi.Core;
using Pragmatic.TemplateApi.Core.Options;
using Pragmatic.TemplateApi.Core.Services;
using Pragmatic.TemplateApi.Database;
using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Instrumentation;

public class DayOverviewJobHandler
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IDayOverviewCacheStore _cacheStore;
    private readonly ILlmClient _llmClient;
    private readonly HangfireOptions _retry;
    private readonly ILogger<DayOverviewJobHandler> _logger;

    public DayOverviewJobHandler(
        ApplicationDbContext dbContext,
        IDayOverviewCacheStore cacheStore,
        ILlmClient llmClient,
        IOptions<HangfireOptions> retry,
        ILogger<DayOverviewJobHandler> logger)
    {
        _dbContext = dbContext;
        _cacheStore = cacheStore;
        _llmClient = llmClient;
        _retry = retry.Value;
        _logger = logger;
    }

    public async Task Generate(string userId, DateOnly dayKey, string taskListHash)
    {
        var row = await _cacheStore.FindAsync(userId, dayKey, taskListHash, CancellationToken.None);

        // A non-Pending row means a newer claim superseded this job (or it was already
        // resolved); acting on it would overwrite fresher state, so abort silently.
        if (row is null || row.Status != DayOverviewStatus.Pending)
        {
            _logger.LogInformation(
                "day-overview.job.skipped user={UserId} day={DayKey} hash={TaskListHash} status={Status}",
                userId, dayKey, taskListHash, row?.Status.ToString());

            return;
        }

        // Re-validate the open task set: if it changed while the job was queued, the newer
        // request has already claimed and enqueued its own hash, so this job writes nothing.
        var openItems = await _dbContext.TodoRecords
            .Where(r => r.UserId == userId && r.Open)
            .ToListAsync();

        if (DayOverviewBuilder.ComputeTaskListHash(openItems.Select(r => r.ItemId)) != taskListHash)
        {
            await _cacheStore.MarkSupersededAsync(row.Id, CancellationToken.None);
            _logger.LogInformation(
                "day-overview.job.superseded user={UserId} day={DayKey} hash={TaskListHash}",
                userId, dayKey, taskListHash);

            return;
        }

        var sample = DayOverviewBuilder.SelectSample(openItems);

        try
        {
            var overview = await _llmClient.CompleteAsync(
                userId,
                DayOverviewBuilder.SystemPrompt,
                DayOverviewBuilder.BuildUserPrompt(sample),
                CancellationToken.None);

            await _cacheStore.MarkReadyAsync(row.Id, overview, CancellationToken.None);
            _logger.LogInformation(
                "day-overview.job.completed user={UserId} day={DayKey} hash={TaskListHash}",
                userId, dayKey, taskListHash);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            var attempts = await _cacheStore.IncrementAttemptsAsync(row.Id, CancellationToken.None);
            _logger.LogWarning(
                ex,
                "day-overview.job.failed user={UserId} day={DayKey} hash={TaskListHash} attempt={Attempts}",
                userId, dayKey, taskListHash, attempts);

            // Rethrow so Hangfire retries; once the budget is spent, park the row as Failed.
            if (attempts >= _retry.MaxAttempts)
                await _cacheStore.MarkFailedAsync(row.Id, CancellationToken.None);

            throw;
        }
    }
}
