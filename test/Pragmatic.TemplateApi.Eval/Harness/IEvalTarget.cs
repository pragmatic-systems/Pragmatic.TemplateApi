namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// Adapter for one LLM-enrichment feature under test. A feature plugs into the harness
/// by implementing this interface and registering the target in the composition root
/// (see <c>EvalHost</c>); its cases live in <c>cases/&lt;Feature&gt;/*.json</c>.
/// </summary>
public interface IEvalTarget
{
    /// <summary>Feature key — must match the <c>cases/</c> subfolder name.</summary>
    string Feature { get; }

    /// <summary>Feature-specific checks (e.g. the deterministic contract) — run live and offline.</summary>
    IReadOnlyList<IEvalCheck> Checks { get; }

    /// <summary>
    /// Feature-specific projection of a case, for the target's own checks
    /// (day-overview: the selected sample + seed items). May be null when the case
    /// input is invalid — checks treat that as a failure.
    /// </summary>
    object? Subject(EvalCase c);

    /// <summary>One LLM invocation of the real pipeline for this case. No checks here — the engine composes them.</summary>
    Task<LlmCompletion> InvokeAsync(EvalCase c, CancellationToken ct);
}
