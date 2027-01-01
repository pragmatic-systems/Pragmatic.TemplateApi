using Shouldly;
using Xunit.Sdk;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Live-LLM evaluation (eval-plan.md §3.2/§3.4): each scenario runs
/// <c>Eval:Repetitions</c> times through the real pipeline; a hard check failing on
/// any run is a regression (unless <c>Eval:FailOnHardCheck</c> is false).
/// </summary>
[Trait("category", "eval")]
public class ScenarioEvalTests
{
    public static IEnumerable<object[]> Scenarios()
        => ScenarioLoader.LoadAll().Select(scenario => new object[] { scenario });

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task ScenarioProducesAcceptableOverview(Scenario scenario)
    {
        Assert.SkipUnless(LlmAvailability.IsReachable, LlmAvailability.SkipReason ?? "LLM endpoint not reachable");

        var config = EvalConfig.Load();
        using var runner = PipelineRunner.Create(config);

        var results = new List<PipelineRunResult>();
        for (var i = 1; i <= config.Eval.Repetitions; i++)
            results.Add(await runner.RunAsync(i, scenario, TestContext.Current.CancellationToken));

        var failed = results.Where(r => !r.Passed).ToList();

        if (config.Eval.FailOnHardCheck)
        {
            failed.ShouldBeEmpty(BuildFailureReport(scenario, results, failed.Count));
        }
        else if (failed.Count > 0)
        {
            Console.WriteLine($"[eval warning] {scenario.Id}: {failed.Count}/{results.Count} run(s) failed hard checks (soft mode).");
        }
    }

    private static string BuildFailureReport(Scenario scenario, IReadOnlyList<PipelineRunResult> results, int failedCount)
    {
        var lines = new List<string>
        {
            $"scenario '{scenario.Id}': {failedCount}/{results.Count} run(s) failed hard checks.",
        };
        foreach (var run in results.Where(r => !r.Passed))
        {
            lines.Add($"  run {run.RunIndex} ({run.Latency.TotalSeconds:0.0}s){(run.Error is null ? string.Empty : $" — {run.Error}")}");
            lines.AddRange(run.Checks.Select(check => $"    {check.Display}"));
            if (run.Overview is { } overview)
                lines.Add($"    output: {Truncate(overview.Trim(), 300)}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";
}
