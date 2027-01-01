using Microsoft.Extensions.Configuration;
using Pragmatic.TemplateApi.Core.Options;

namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// Eval-run options (repetitions, judging, gating). The LLM settings deliberately
/// reuse <see cref="LlmOptions"/> from Core — one options type, one config section.
/// </summary>
public sealed record EvalOptions
{
    public int Repetitions { get; init; } = 3;
    public string JudgeModel { get; init; } = "qwen/qwen3.8-27b";
    public double JudgeScoreThreshold { get; init; } = 3.0;
    public bool FailOnHardCheck { get; init; } = true;
}

/// <summary>
/// appsettings.json + environment overrides (e.g. <c>Llm__Endpoint</c>,
/// <c>Eval__Repetitions</c>). Carries the raw <see cref="IConfiguration"/> so the
/// composition root can feed the same source to Core's <c>WithLlm()</c>.
/// </summary>
public sealed record EvalConfig(IConfiguration Configuration, LlmOptions Llm, EvalOptions Eval)
{
    public static EvalConfig Load(string? baseDir = null)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(baseDir ?? AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();

        var llm = configuration.GetSection(LlmOptions.SectionName).Get<LlmOptions>() ?? new LlmOptions();
        var eval = configuration.GetSection("Eval").Get<EvalOptions>() ?? new EvalOptions();

        return new EvalConfig(configuration, llm, eval);
    }
}
