using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// One seeded todo item for a scenario. <c>DueInHours</c> is relative to the run's
/// base time, so scenarios are stable across days. Values must be distinct within
/// a scenario — the oldest-first contract check orders by due date only.
/// </summary>
public sealed record ScenarioSeed(string Title, string? Description, double DueInHours);

public sealed record ScenarioExpect(
    bool? Busy,
    IReadOnlyList<string>? MustMentionAny,
    IReadOnlyList<string>? MustNotMentionAny,
    string? Language);

public sealed record Scenario(string Id, string? Description, IReadOnlyList<ScenarioSeed> Seed, ScenarioExpect Expect)
{
    public IReadOnlyList<TodoRecord> ToRecords(DateTimeOffset baseTime) => Seed
        .Select(s => TodoRecord.Create(Guid.NewGuid(), "eval-user", s.Title, s.Description, baseTime.AddHours(s.DueInHours)))
        .ToList();
}
