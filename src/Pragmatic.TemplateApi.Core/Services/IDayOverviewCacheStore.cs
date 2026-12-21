using Microsoft.EntityFrameworkCore;
using Pragmatic.TemplateApi.Database;
using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Core.Services;

/// <summary>
/// Persistence for the per-day day-overview cache. Status transitions are CAS-guarded
/// (only Pending rows may advance) so a stale job can never clobber a newer state.
/// </summary>
public interface IDayOverviewCacheStore
{
    Task<DayOverviewRecord?> FindAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically claims the (user, day, task-set) for generation: inserts a new Pending row,
    /// or re-arms one left Superseded by an aborted job. Losers of the race get false.
    /// </summary>
    Task<bool> TryClaimAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken);

    Task MarkReadyAsync(Guid id, string overview, CancellationToken cancellationToken);

    Task MarkFailedAsync(Guid id, CancellationToken cancellationToken);

    Task MarkSupersededAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Bumps the attempt counter on a Pending row and returns the new count (0 if the row is no longer Pending).
    /// </summary>
    Task<int> IncrementAttemptsAsync(Guid id, CancellationToken cancellationToken);
}


public class DayOverviewCacheStore : IDayOverviewCacheStore
{
    private readonly ApplicationDbContext _dbContext;

    public DayOverviewCacheStore(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<DayOverviewRecord?> FindAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken)
        => _dbContext.DayOverviewRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.UserId == userId && r.DayKey == dayKey && r.TaskListHash == taskListHash, cancellationToken);

    public async Task<bool> TryClaimAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken)
    {
        // The unique (user_id, day_key, task_list_hash) constraint is the de-dupe token:
        // exactly one caller wins the insert (or re-arms a Superseded row) and may enqueue.
        var claimed = await _dbContext.Database
            .SqlQuery<Guid>($"""
                INSERT INTO day_overview_cache (user_id, day_key, task_list_hash, status, attempts)
                VALUES ({userId}, {dayKey}, {taskListHash}, 'Pending', 0)
                ON CONFLICT (user_id, day_key, task_list_hash)
                DO UPDATE SET status = 'Pending', attempts = 0, updated_at = now()
                WHERE day_overview_cache.status = 'Superseded'
                RETURNING id;
                """)
            .ToListAsync(cancellationToken);

        return claimed.Count > 0;
    }

    public Task MarkReadyAsync(Guid id, string overview, CancellationToken cancellationToken)
        => _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE day_overview_cache SET status = 'Ready', overview = {overview}, updated_at = now() WHERE id = {id} AND status = 'Pending';",
            cancellationToken);

    public Task MarkFailedAsync(Guid id, CancellationToken cancellationToken)
        => _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE day_overview_cache SET status = 'Failed', updated_at = now() WHERE id = {id} AND status = 'Pending';",
            cancellationToken);

    public Task MarkSupersededAsync(Guid id, CancellationToken cancellationToken)
        => _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE day_overview_cache SET status = 'Superseded', updated_at = now() WHERE id = {id} AND status = 'Pending';",
            cancellationToken);

    public async Task<int> IncrementAttemptsAsync(Guid id, CancellationToken cancellationToken)
    {
        var attempts = await _dbContext.Database
            .SqlQuery<int>($"UPDATE day_overview_cache SET attempts = attempts + 1, updated_at = now() WHERE id = {id} AND status = 'Pending' RETURNING attempts;")
            .ToListAsync(cancellationToken);

        return attempts.Count > 0 ? attempts[0] : 0;
    }
}
