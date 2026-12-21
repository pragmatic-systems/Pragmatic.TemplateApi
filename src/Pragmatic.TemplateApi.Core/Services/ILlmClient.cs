using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Pragmatic.TemplateApi.Core.Model;

namespace Pragmatic.TemplateApi.Core.Services;

public interface ILlmClient
{
    Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken);
}

public sealed class LlmClient : ILlmClient
{
    public const string ClientName = "lmstudio";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly LlmOptions _options;

    public LlmClient(IHttpClientFactory httpClientFactory, IOptions<LlmOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    public async Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(ClientName);

        var request = new ChatCompletionsRequest(
            _options.Model,
            [
                new ChatMessage("system", systemPrompt),
                new ChatMessage("user", userPrompt),
            ],
            _options.MaxOutputTokens,
            _options.Temperature);

        var response = await client.PostAsJsonAsync("chat/completions", request, cancellationToken);

        using (response)
        {
            var result = await response.Content.ReadFromJsonAsync<ChatCompletionsResponse>(cancellationToken);

            return result?.choices?.FirstOrDefault()?.message?.content ?? string.Empty;
        }
    }

    private sealed record ChatCompletionsRequest(string model, ChatMessage[] messages, int max_tokens, double temperature);

    private sealed record ChatMessage(string role, string content);

    private sealed record ChatCompletionsResponse(List<ChatChoice>? choices);

    private sealed record ChatChoice(ChatMessage? message);
}
