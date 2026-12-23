namespace Pragmatic.TemplateApi.Core.Options;

/// <summary>
/// Local LLM settings: an OpenAI-compatible chat completions endpoint.
/// </summary>
public sealed class LlmOptions
{
    public const string SectionName = "Llm";

    public string Endpoint { get; init; } = "http://localhost:1234/v1";

    public string Model { get; init; } = "qwen/qwen3.8-27b";

    public int MaxOutputTokens { get; init; } = 300;

    public double Temperature { get; init; } = 0.7;

    public int TimeoutSeconds { get; init; } = 120;
}
