using Pragmatic.TemplateApi.Eval.Harness;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Once-per-process reachability gate for live tests: probes the endpoint a single
/// time and skips (not fails) when the LLM is down, so default builds never depend
/// on a live model.
/// </summary>
internal static class LlmGate
{
    private static readonly Lazy<Task<ProbeResult>> Probe = new(() =>
        new EndpointProbe(EvalConfig.Load().Llm.Endpoint).ProbeAsync(timeoutSeconds: 5));

    public static async Task EnsureAvailableAsync()
    {
        var probe = await Probe.Value;
        Assert.SkipUnless(probe.Reachable, probe.SkipReason ?? "LLM endpoint not reachable");
    }

    public static ProbeResult Current => Probe.Value.GetAwaiter().GetResult();
}
