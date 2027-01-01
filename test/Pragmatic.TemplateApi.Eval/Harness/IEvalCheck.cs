namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// A deterministic gate over one run. Generic checks are shared by all features;
/// feature checks are declared by the target. Checks that need the output opt out
/// of offline (contract-only) runs via <see cref="Applies"/>.
/// </summary>
public interface IEvalCheck
{
    string Name { get; }

    bool Applies(EvalContext ctx) => true;

    CheckResult Evaluate(EvalContext ctx);
}
