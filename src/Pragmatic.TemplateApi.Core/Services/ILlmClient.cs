using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Pragmatic.TemplateApi.Core.Options;

namespace Pragmatic.TemplateApi.Core.Services;

public interface ILlmClient
{
    Task<string> CompleteAsync(string userId, string systemPrompt, string userPrompt, CancellationToken cancellationToken);
}

public sealed class LlmClient : ILlmClient
{
    public const string ClientName = "lmstudio";
    public const string PartitionTagHeader = "X-Partition-Tag";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly LlmOptions _options;

    public LlmClient(IHttpClientFactory httpClientFactory, IOptions<LlmOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    public async Task<string> CompleteAsync(string userId, string systemPrompt, string userPrompt, CancellationToken cancellationToken)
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

        var message = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
        {
            Content = JsonContent.Create(request),
        };

        message.Headers.Add(PartitionTagHeader, userId);

        var response = await client.SendAsync(message, cancellationToken);

        using (response)
        {
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<ChatCompletionsResponse>(cancellationToken);

            var content = result?.choices?.FirstOrDefault()?.message?.content;
            if (string.IsNullOrWhiteSpace(content))
                throw new InvalidOperationException("LLM response did not contain a completion.");

            return content;
        }
    }

    private sealed record ChatCompletionsRequest(string model, ChatMessage[] messages, int max_tokens, double temperature);

    private sealed record ChatMessage(string role, string content);

    private sealed record ChatCompletionsResponse(List<ChatChoice>? choices);

    private sealed record ChatChoice(ChatMessage? message);
}
