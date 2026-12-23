namespace Pragmatic.TemplateApi.Database.Model;

/// <summary>
/// One day-overview cache row, keyed by (user, day, hash of the user's open task ids).
/// The unique key doubles as the de-dupe token: winning the insert wins the right to enqueue.
/// </summary>
public class DayOverviewRecord
{
    public Guid Id { get; set; }

    required public string UserId { get; set; }

    public DateOnly DayKey { get; set; }

    required public string TaskListHash { get; set; }

    public string Status { get; set; } = DayOverviewStatus.Pending;

    public string? Overview { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
