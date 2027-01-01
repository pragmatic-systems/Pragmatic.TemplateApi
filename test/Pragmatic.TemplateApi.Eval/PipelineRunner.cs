using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pragmatic.TemplateApi.Core;
using Pragmatic.TemplateApi.Core.Services;

namespace Pragmatic.TemplateApi.Eval;

public sealed record PipelineRunResult(
    int RunIndex,
    string? Overview,
    DayOverviewBuilder.Sample Sample,
    TimeSpan Latency,
    IReadOnlyList<HardCheckResult> Checks,
    string? Error)
{
    public bool Passed => Error is null && Checks.All(check => check.Passed);
}

/// <summary>
/// In-process execution of the real enrichment pipeline (eval-plan.md §3.3):
/// <see cref="DayOverviewBuilder"/> selection + prompt building and the production
/// <see cref="LlmClient"/> over a named <see cref="IHttpClientFactory"/> client —
/// no TestServer, no containers.
/// </summary>
public sealed class PipelineRunner : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly ILlmClient _llmClient;

    private PipelineRunner(IServiceProvider services)
    {
        _services = services;
        _llmClient = services.GetRequiredService<ILlmClient>();
    }

    public static PipelineRunner Create(EvalConfig config)
    {
        var coreLlm = new Core.Options.LlmOptions
        {
            Endpoint = config.Llm.Endpoint,
            Model = config.Llm.Model,
            MaxOutputTokens = config.Llm.MaxOutputTokens,
            Temperature = config.Llm.Temperature,
            TimeoutSeconds = config.Llm.TimeoutSeconds,
        };

        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(coreLlm));
        services.AddHttpClient(LlmClient.ClientName, client =>
        {
            client.BaseAddress = new Uri(coreLlm.Endpoint.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(coreLlm.TimeoutSeconds);
        });
        services.AddSingleton<ILlmClient, LlmClient>();

        return new PipelineRunner(services.BuildServiceProvider());
    }

    public async Task<PipelineRunResult> RunAsync(int runIndex, Scenario scenario, CancellationToken cancellationToken = default)
    {
        var records = scenario.ToRecords(DateTimeOffset.UtcNow);
        var sample = DayOverviewBuilder.SelectSample(records);
        var prompt = DayOverviewBuilder.BuildUserPrompt(sample);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        string? overview;
        string? error;
        try
        {
            overview = await _llmClient.CompleteAsync("eval-user", DayOverviewBuilder.SystemPrompt, prompt, cancellationToken);
            error = null;
        }
        catch (Exception ex)
        {
            overview = null;
            error = $"{ex.GetType().Name}: {ex.Message}";
        }
        finally
        {
            stopwatch.Stop();
        }

        var checks = string.IsNullOrWhiteSpace(overview)
            ? [new HardCheckResult("completion", false, error ?? "LLM returned an empty completion.")]
            : HardChecks.Evaluate(scenario, sample, overview, records.Select(r => r.ItemId).ToList());

        return new PipelineRunResult(runIndex, overview, sample, stopwatch.Elapsed, checks, error);
    }

    public void Dispose() => (_services as IDisposable)?.Dispose();
}
