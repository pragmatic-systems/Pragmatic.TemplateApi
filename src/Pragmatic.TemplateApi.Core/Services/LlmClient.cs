using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Pragmatic.TemplateApi.Core.Model;

namespace Pragmatic.TemplateApi.Core.Services;

public sealed class LlmClient : ILlmClient
{
    public const string ClientName = "lmstudio";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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

        HttpResponseMessage response;
        try
        {
            response = await client.PostAsJsonAsync("chat/completions", request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmRequestException("The LLM service could not be reached.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LlmRequestException("The LLM service timed out.", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new LlmRequestException($"The LLM service returned {(int)response.StatusCode} {response.StatusCode}.");
            }

            var result = JsonSerializer.Deserialize<ChatCompletionsResponse>(body, JsonOptions);
            var content = result?.choices?.FirstOrDefault()?.message?.content;

            if (string.IsNullOrWhiteSpace(content))
            {
                throw new LlmRequestException("The LLM service returned an empty completion.");
            }

            return content.Trim();
        }
    }

    private sealed record ChatCompletionsRequest(string model, ChatMessage[] messages, int max_tokens, double temperature);

    private sealed record ChatMessage(string role, string content);

    private sealed record ChatCompletionsResponse(List<ChatChoice>? choices);

    private sealed record ChatChoice(ChatMessage? message);
}
