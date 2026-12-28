using Microsoft.Extensions.Configuration;

namespace Pragmatic.TemplateApi.Eval;

public sealed class LlmOptions
{
    public string Endpoint { get; init; } = "http://localhost:1234/v1";
    public string Model { get; init; } = "qwen/qwen3.8-27b";
    public int MaxOutputTokens { get; init; } = 300;
    public double Temperature { get; init; } = 0.7;
    public int TimeoutSeconds { get; init; } = 120;
}

public sealed class EvalOptions
{
    public int Repetitions { get; init; } = 3;
    public string JudgeModel { get; init; } = "qwen/qwen3.8-27b";
    public double JudgeScoreThreshold { get; init; } = 3.0;
    public bool FailOnHardCheck { get; init; } = true;
}

public sealed record EvalConfig(LlmOptions Llm, EvalOptions Eval)
{
    // appsettings.json + env overrides (e.g. Llm__Endpoint, Eval__Repetitions).
    public static EvalConfig Load(string? baseDir = null)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(baseDir ?? AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();

        var llm = new LlmOptions();
        configuration.GetSection("Llm").Bind(llm);

        var eval = new EvalOptions();
        configuration.GetSection("Eval").Bind(eval);

        return new EvalConfig(llm, eval);
    }
}
