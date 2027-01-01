using Pragmatic.TemplateApi.Core;
using Shouldly;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Deterministic contract of the scenario dataset (eval-plan.md §3.2): busy flag,
/// total open count, sampled count and oldest-first ordering. Runs without an LLM,
/// so it is cheap regression protection on every build.
/// </summary>
[Trait("category", "eval")]
public class ScenarioContractTests
{
    public static IEnumerable<object[]> Scenarios()
        => ScenarioLoader.LoadAll().Select(scenario => new object[] { scenario });

    [Fact]
    public void ScenarioDatasetLoadsTenOrMoreScenarios()
    {
        var scenarios = ScenarioLoader.LoadAll();

        scenarios.Count.ShouldBeGreaterThanOrEqualTo(10);
        scenarios.Select(s => s.Id).Distinct().Count().ShouldBe(scenarios.Count, "scenario ids must be unique");
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void ScenarioSatisfiesDeterministicContract(Scenario scenario)
    {
        var sample = DayOverviewBuilder.SelectSample(scenario.ToRecords(DateTimeOffset.UtcNow));

        var failures = new List<string>();
        if (scenario.Expect.Busy is { } expectedBusy && sample.IsBusy != expectedBusy)
            failures.Add($"busy flag: expected {expectedBusy}, got {sample.IsBusy}");

        if (sample.TotalOpen != scenario.Seed.Count)
            failures.Add($"totalOpen: expected {scenario.Seed.Count}, got {sample.TotalOpen}");

        var expectedCount = Math.Min(DayOverviewBuilder.MaxItems, scenario.Seed.Count);
        if (sample.Items.Count != expectedCount)
            failures.Add($"sampled count: expected {expectedCount}, got {sample.Items.Count}");

        var expectedTitles = scenario.Seed
            .OrderBy(seed => seed.DueInHours)
            .Take(DayOverviewBuilder.MaxItems)
            .Select(seed => seed.Title)
            .ToList();
        if (!sample.Items.Select(item => item.Title).SequenceEqual(expectedTitles))
        {
            failures.Add($"sampled titles: expected [{string.Join(" | ", expectedTitles)}], " +
                         $"got [{string.Join(" | ", sample.Items.Select(item => item.Title))}]");
        }

        failures.ShouldBeEmpty($"scenario '{scenario.Id}' violates the deterministic contract:\n - " + string.Join("\n - ", failures));
    }
}
