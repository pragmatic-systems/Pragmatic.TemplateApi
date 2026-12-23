namespace Pragmatic.TemplateApi.Database.Model;

/// <summary>
/// Lifecycle of a single day-overview generation, one row per (user, day, open task set).
/// Values are the status strings stored in <c>day_overview_cache.status</c>.
/// </summary>
public static class DayOverviewStatus
{
    /// <summary>Generation claimed; the background job is in flight.</summary>
    public const string Pending = "Pending";

    /// <summary>LLM summary generated and cached.</summary>
    public const string Ready = "Ready";

    /// <summary>Generation failed after all retries.</summary>
    public const string Failed = "Failed";

    /// <summary>The open task set changed before generation finished. Safe to re-claim.</summary>
    public const string Superseded = "Superseded";
}
