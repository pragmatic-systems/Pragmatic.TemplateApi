using Shouldly;

namespace Pragmatic.TemplateApi.Eval;

[Trait("category", "eval")]
[Collection("live-llm")]
public class LlmEndpointTests
{
    [Fact]
    public async Task EndpointServesConfiguredModel()
    {
        Assert.SkipUnless(LlmAvailability.IsReachable, LlmAvailability.SkipReason ?? "LLM endpoint not reachable");

        var config = EvalConfig.Load();
        var (reachable, models, error) = await LlmProbe.GetModelsAsync(config.Llm.Endpoint, timeoutSeconds: 10);

        reachable.ShouldBeTrue($"expected {config.Llm.Endpoint}/models to be reachable, but: {error}");
        models.ShouldContain(config.Llm.Model, $"models served: {string.Join(", ", models)}");
    }
}
