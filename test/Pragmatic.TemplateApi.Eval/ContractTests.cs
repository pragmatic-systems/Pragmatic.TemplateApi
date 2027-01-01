using Pragmatic.TemplateApi.Eval.Harness;
using Shouldly;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Deterministic contract of the case dataset (eval-plan.md §3.2): runs without an LLM,
/// so it is cheap regression protection on every build. The contract itself lives in
/// each target's checks (e.g. <c>DayOverviewContractCheck</c>) — one implementation,
/// shared with the live gate.
/// </summary>
[Trait("category", "eval")]
public class ContractTests
{
    [Fact]
    public void CaseDatasetLoadsTenOrMoreCases()
    {
        var cases = Host.AllCases;

        cases.Count.ShouldBeGreaterThanOrEqualTo(10);
        cases.Select(c => c.Case.Id).Distinct().Count().ShouldBe(cases.Count, "case ids must be unique");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void CaseSatisfiesDeterministicContract(string feature, EvalCase c)
    {
        var host = Host.Instance;
        var target = host.Targets.Resolve(feature);
        var results = host.Engine.ValidateOffline(target, c);

        var failures = results.Where(result => !result.Passed).Select(result => result.Display).ToList();
        failures.ShouldBeEmpty($"case '{c.Id}' violates the deterministic contract:\n - " + string.Join("\n - ", failures));
    }

    public static IEnumerable<object[]> Cases()
        => Host.AllCases.Select(pair => new object[] { pair.Feature, pair.Case });
}
