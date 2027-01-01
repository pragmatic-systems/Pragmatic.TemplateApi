using System.Text.Json;

namespace Pragmatic.TemplateApi.Eval;

public static class ScenarioLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<Scenario> LoadAll(string? baseDir = null)
    {
        var dir = Path.Combine(baseDir ?? AppContext.BaseDirectory, "scenarios");
        if (!Directory.Exists(dir))
            return [];

        return Directory.EnumerateFiles(dir, "*.json")
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path =>
            {
                var scenario = JsonSerializer.Deserialize<Scenario>(File.ReadAllText(path), JsonOptions);
                if (scenario?.Seed is null)
                    throw new InvalidDataException($"Invalid scenario file: {path}");
                return scenario;
            })
            .ToList();
    }
}
