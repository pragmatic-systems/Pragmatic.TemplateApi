using Pragmatic.TemplateApi.Eval.Harness;
using Shouldly;

namespace Pragmatic.TemplateApi.Eval;

[Trait("category", "eval")]
public class EndpointTests
{
    [Fact]
    public async Task EndpointServesConfiguredModel()
    {
        await LlmGate.EnsureAvailableAsync();

        var config = Host.Instance.Config;
        var probe = await new EndpointProbe(config.Llm.Endpoint).ProbeAsync(timeoutSeconds: 10, TestContext.Current.CancellationToken);

        probe.Reachable.ShouldBeTrue($"expected {config.Llm.Endpoint}/models to be reachable, but: {probe.Error}");
        probe.Models.ShouldContain(config.Llm.Model, $"models served: {string.Join(", ", probe.Models)}");
    }
}
