using Pragmatic.TemplateApi.Eval.Harness;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Shared per-process instances for the test classes: one composition root and one
/// case discovery, so <c>MemberData</c> and live runs resolve targets and cases
/// identically.
/// </summary>
internal static class Host
{
    public static EvalHost Instance { get; } = EvalHost.Create();

    public static IReadOnlyList<(string Feature, EvalCase Case)> AllCases { get; } = CaseSource.LoadAll();
}
