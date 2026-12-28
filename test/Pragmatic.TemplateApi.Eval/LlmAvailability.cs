namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Probes the LLM endpoint once per process so eval tests can gate on it via
/// <see cref="IsReachable"/> / <see cref="SkipReason"/> (<c>Assert.SkipUnless</c> at runtime).
/// </summary>
internal static class LlmAvailability
{
    private sealed record Result(bool Reachable, string? Error);

    private static readonly Lazy<Result> probe = new(() =>
    {
        var endpoint = EvalConfig.Load().Llm.Endpoint;
        var (reachable, _, error) = LlmProbe
            .GetModelsAsync(endpoint, timeoutSeconds: 5)
            .GetAwaiter().GetResult();

        return new Result(reachable, error);
    });

    public static bool IsReachable => probe.Value.Reachable;

    public static string? SkipReason => IsReachable
        ? null
        : $"LLM endpoint not reachable ({probe.Value.Error}). Start LM Studio with the configured model, " +
          $"or set Llm__Endpoint to a live OpenAI-compatible /v1 endpoint (container: http://host.docker.internal:1234/v1).";
}
