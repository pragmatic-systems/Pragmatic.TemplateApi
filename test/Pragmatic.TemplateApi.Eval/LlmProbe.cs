using System.Text.Json;

namespace Pragmatic.TemplateApi.Eval;

public static class LlmProbe
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<(bool Reachable, IReadOnlyList<string> Models, string? Error)> GetModelsAsync(string endpoint, int timeoutSeconds)
    {
        try
        {
            using var client = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(timeoutSeconds) })
            {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds),
            };

            using var response = await client.GetAsync(new Uri(endpoint.TrimEnd('/') + "/models"));
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var payload = JsonSerializer.Deserialize<ModelsResponse>(json, JsonOptions);
            var models = payload?.Data?
                .Where(m => !string.IsNullOrWhiteSpace(m.Id))
                .Select(m => m.Id!)
                .ToList() ?? [];

            return (true, models, null);
        }
        catch (Exception ex)
        {
            return (false, [], $"{ex.GetType().Name}: {ex.Message}");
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
