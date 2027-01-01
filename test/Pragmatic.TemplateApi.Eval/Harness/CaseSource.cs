using System.Text.Json;

namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// Case discovery: <c>cases/&lt;feature&gt;/*.json</c>, where the folder name is the
/// feature key and each file is one <see cref="EvalCase"/>. Adding a case means adding
/// a JSON file — no code.
/// </summary>
public static class CaseSource
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new EvalExpectation.JsonConverter() },
    };

    public static IReadOnlyList<(string Feature, EvalCase Case)> LoadAll(string? baseDir = null)
    {
        var root = Path.Combine(baseDir ?? AppContext.BaseDirectory, "cases");
        if (!Directory.Exists(root))
            return [];

        var cases = new List<(string, EvalCase)>();
        foreach (var featureDir in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
        {
            var feature = Path.GetFileName(featureDir);
            foreach (var path in Directory.EnumerateFiles(featureDir, "*.json").OrderBy(p => p, StringComparer.Ordinal))
            {
                var c = JsonSerializer.Deserialize<EvalCase>(File.ReadAllText(path), JsonOptions);
                if (c is null || string.IsNullOrWhiteSpace(c.Id))
                    throw new InvalidDataException($"Invalid case file: {path}");
                cases.Add((feature, c));
            }
        }

        return cases;
    }
}
