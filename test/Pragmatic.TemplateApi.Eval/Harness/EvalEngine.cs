namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// Composes a target's invocation with the applicable checks. Live runs gate the
/// output; offline runs gate the case's deterministic contract without any LLM call.
/// Both paths execute the same feature checks, so the contract has one implementation.
/// </summary>
public sealed class EvalEngine
{
    private readonly IReadOnlyList<IEvalCheck> _genericChecks;

    public EvalEngine(IEnumerable<IEvalCheck> genericChecks)
        => _genericChecks = genericChecks.ToList();

    public async Task<EvalRun> RunLiveAsync(IEvalTarget target, EvalCase c, int runIndex, CancellationToken ct)
    {
        var completion = await target.InvokeAsync(c, ct);
        var ctx = new EvalContext(target, c, completion.Output);
        var checks = ApplicableChecks(ctx).Select(check => check.Evaluate(ctx)).ToList();
        return new EvalRun(runIndex, completion.Output, completion.Latency, checks, completion.Error);
    }

    public IReadOnlyList<CheckResult> ValidateOffline(IEvalTarget target, EvalCase c)
    {
        var ctx = new EvalContext(target, c, null);
        return ApplicableChecks(ctx).Select(check => check.Evaluate(ctx)).ToList();
    }

    private IEnumerable<IEvalCheck> ApplicableChecks(EvalContext ctx)
        => _genericChecks.Concat(ctx.Target.Checks).Where(check => check.Applies(ctx));
}
