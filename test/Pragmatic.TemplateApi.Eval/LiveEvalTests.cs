using Pragmatic.TemplateApi.Eval.Harness;
using Shouldly;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Live-LLM evaluation (eval-plan.md §3.2/§3.4): each case runs <c>Eval:Repetitions</c>
/// times through the real pipeline; a check failing on any run is a regression
/// (unless <c>Eval__FailOnHardCheck</c> is false).
/// </summary>
[Trait("category", "eval")]
public class LiveEvalTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task CaseProducesAcceptableOutput(string feature, EvalCase c)
    {
        await LlmGate.EnsureAvailableAsync();

        var host = Host.Instance;
        var target = host.Targets.Resolve(feature);
        var config = host.Config;

        var results = new List<EvalRun>();
        for (var i = 1; i <= config.Eval.Repetitions; i++)
            results.Add(await host.Engine.RunLiveAsync(target, c, i, TestContext.Current.CancellationToken));

        var failed = results.Where(run => !run.Passed).ToList();

        if (config.Eval.FailOnHardCheck)
        {
            failed.ShouldBeEmpty(BuildFailureReport(c, results, failed.Count));
        }
        else if (failed.Count > 0)
        {
            Console.WriteLine($"[eval warning] {c.Id}: {failed.Count}/{results.Count} run(s) failed hard checks (soft mode).");
        }
    }

    public static IEnumerable<object[]> Cases()
        => Host.AllCases.Select(pair => new object[] { pair.Feature, pair.Case });

    private static string BuildFailureReport(EvalCase c, IReadOnlyList<EvalRun> results, int failedCount)
    {
        var lines = new List<string>
        {
            $"case '{c.Id}': {failedCount}/{results.Count} run(s) failed.",
        };
        foreach (var run in results.Where(r => !r.Passed))
        {
            lines.Add($"  run {run.RunIndex} ({run.Latency.TotalSeconds:0.0}s){(run.Error is null ? string.Empty : $" — {run.Error}")}");
            lines.AddRange(run.Checks.Select(check => $"    {check.Display}"));
            if (run.Output is { } output)
                lines.Add($"    output: {Truncate(output.Trim(), 300)}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";
}
