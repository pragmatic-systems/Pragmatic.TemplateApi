using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// One evaluation case: feature-specific input (opaque to the harness) plus the generic
/// expectations. Feature-specific expectation fields (e.g. day-overview's <c>busy</c>)
/// live in <see cref="EvalExpectation.Extras"/> and are interpreted by the feature's checks.
/// </summary>
public sealed class EvalCase
{
    [JsonConstructor]
    public EvalCase(string id, string? description, JsonElement input, EvalExpectation? expect)
    {
        Id = id;
        Description = description;
        Input = input;
        Expect = expect ?? EvalExpectation.Empty;
    }

    public string Id { get; init; }
    public string? Description { get; init; }
    public JsonElement Input { get; init; }
    public EvalExpectation Expect { get; init; }
}

/// <summary>
/// Generic expectations shared by all features. Unknown JSON properties are collected
/// into <see cref="Extras"/> so features can declare their own expectations without the
/// harness knowing about them.
/// </summary>
public sealed class EvalExpectation
{
    public IReadOnlyList<string>? MustMentionAny { get; init; }
    public IReadOnlyList<string>? MustNotMentionAny { get; init; }
    public string? Language { get; init; }
    public IReadOnlyDictionary<string, JsonElement> Extras { get; init; } = new Dictionary<string, JsonElement>();

    public static readonly EvalExpectation Empty = new();

    public sealed class JsonConverter : JsonConverter<EvalExpectation>
    {
        public override EvalExpectation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return Empty;

            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            var extras = new Dictionary<string, JsonElement>();
            IReadOnlyList<string>? mustMention = null;
            IReadOnlyList<string>? mustNotMention = null;
            string? language = null;

            foreach (var property in root.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "mustMentionAny":
                        mustMention = property.Value.Deserialize<IReadOnlyList<string>>(options);
                        break;
                    case "mustNotMentionAny":
                        mustNotMention = property.Value.Deserialize<IReadOnlyList<string>>(options);
                        break;
                    case "language":
                        language = property.Value.GetString();
                        break;
                    default:
                        extras[property.Name] = property.Value.Clone();
                        break;
                }
            }

            return new EvalExpectation
            {
                MustMentionAny = mustMention,
                MustNotMentionAny = mustNotMention,
                Language = language,
                Extras = extras,
            };
        }

        public override void Write(Utf8JsonWriter writer, EvalExpectation value, JsonSerializerOptions options)
            => throw new NotSupportedException("EvalExpectation is read-only.");
    }
}

/// <summary>What a target produced for one invocation, before the checks run.</summary>
public sealed record LlmCompletion(string? Output, TimeSpan Latency, string? Error);

/// <summary>One full evaluation run: the output plus every applicable check result.</summary>
public sealed record EvalRun(int RunIndex, string? Output, TimeSpan Latency, IReadOnlyList<CheckResult> Checks, string? Error)
{
    public bool Passed => Error is null && Checks.All(check => check.Passed);
}

/// <summary>Outcome of one check against one run.</summary>
public sealed record CheckResult(string Name, bool Passed, string? Detail)
{
    public string Display => Passed
        ? $"[ok]   {Name}"
        : $"[FAIL] {Name}{(Detail is null ? string.Empty : $" — {Detail}")}";
}

/// <summary>Everything a check may need: the target, the case and (in live mode) the output.</summary>
public sealed record EvalContext(IEvalTarget Target, EvalCase Case, string? Output);
