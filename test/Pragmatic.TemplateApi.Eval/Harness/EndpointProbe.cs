using System.Text.Json;

namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>Outcome of an endpoint probe, with a ready-to-show skip message.</summary>
public sealed record ProbeResult(bool Reachable, IReadOnlyList<string> Models, string? Error)
{
    public string? SkipReason => Reachable
        ? null
        : $"LLM endpoint not reachable ({Error}). Start LM Studio with the configured model, " +
          $"or set Llm__Endpoint to a live OpenAI-compatible /v1 endpoint (container: http://host.docker.internal:1234/v1).";
}

/// <summary>
/// Probes <c>GET {endpoint}/models</c> with a short timeout so live tests can gate on
/// it. Stateless — construct per endpoint; the tests keep a once-per-process gate.
/// </summary>
public sealed class EndpointProbe
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _endpoint;

    public EndpointProbe(string endpoint) => _endpoint = endpoint;

    public async Task<ProbeResult> ProbeAsync(int timeoutSeconds = 5, CancellationToken ct = default)
    {
        try
        {
            using var client = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(timeoutSeconds) })
            {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds),
            };

            using var response = await client.GetAsync(new Uri(_endpoint.TrimEnd('/') + "/models"), ct);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(ct);
            var payload = JsonSerializer.Deserialize<ModelsResponse>(json, JsonOptions);
            var models = payload?.Data?
                .Where(m => !string.IsNullOrWhiteSpace(m.Id))
                .Select(m => m.Id!)
                .ToList() ?? [];

            return new ProbeResult(true, models, null);
        }
        catch (Exception ex)
        {
            return new ProbeResult(false, [], $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private sealed class ModelsResponse
    {
        public List<ModelEntry>? Data { get; init; }

        public sealed class ModelEntry
        {
            public string? Id { get; init; }
        }
    }
}
