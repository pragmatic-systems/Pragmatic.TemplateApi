using Microsoft.Extensions.DependencyInjection;
using Pragmatic.TemplateApi.Eval.Features;
using Pragmatic.TemplateApi.Eval.Harness;
using Pragmatic.TemplateApi.Instrumentation;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Composition root for the eval harness: one configuration source, one DI container.
/// LLM wiring comes straight from Core/Instrumentation (<see cref="ConfigurationExtensions.WithLlm"/>),
/// so the harness configures the same options the production host uses. Tests and the
/// future CLI entry point both build from here.
/// </summary>
public sealed class EvalHost : IDisposable
{
    public EvalConfig Config { get; }
    public TargetRegistry Targets { get; }
    public EvalEngine Engine { get; }
    public IServiceProvider Services { get; }

    private EvalHost(IServiceProvider services, EvalConfig config)
    {
        Services = services;
        Config = config;
        Targets = new TargetRegistry(services.GetServices<IEvalTarget>());
        Engine = services.GetRequiredService<EvalEngine>();
    }

    public static EvalHost Create(string? baseDir = null)
    {
        var config = EvalConfig.Load(baseDir);

        var services = new ServiceCollection();
        services.WithLlm(config.Configuration);
        services.AddSingleton<IEvalTarget, DayOverviewTarget>();
        services.AddSingleton(new EvalEngine(GenericChecks.All));

        return new EvalHost(services.BuildServiceProvider(), config);
    }

    public void Dispose() => (Services as IDisposable)?.Dispose();
}
