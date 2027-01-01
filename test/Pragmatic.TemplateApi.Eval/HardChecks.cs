using System.Text.RegularExpressions;
using Pragmatic.TemplateApi.Core;

namespace Pragmatic.TemplateApi.Eval;

public sealed record HardCheckResult(string Name, bool Passed, string? Detail)
{
    public string Display => Passed
        ? $"[ok]   {Name}"
        : $"[FAIL] {Name}{(Detail is null ? string.Empty : $" — {Detail}")}";
}

/// <summary>
/// Deterministic quality gates for LLM output (eval-plan.md §3.4). Evaluated in-process
/// on every scenario output; a failed check on any run is a regression.
/// </summary>
public static class HardChecks
{
    private static readonly string[] PromptFragmentMarkers = ["instruction", "openTaskCount", "isBusy"];

    private static readonly Regex GuidPattern = new(
        "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}",
        RegexOptions.Compiled);

    public static IReadOnlyList<HardCheckResult> Evaluate(
        Scenario scenario,
        DayOverviewBuilder.Sample sample,
        string overview,
        IReadOnlyCollection<Guid> seedItemIds)
    {
        var text = overview.Trim();
        var checks = new List<HardCheckResult>
        {
            Check("non-empty", text.Length > 0, "output was empty"),
        };

        var sentences = CountSentences(text);
        checks.Add(Check("sentence-count", sentences is >= 2 and <= 4, $"{sentences} sentence(s); expected 2-4"));

        checks.Add(Check("no-json-leakage", !text.Contains("{\"", StringComparison.Ordinal), "output contains a JSON fragment"));

        var fragments = PromptFragmentMarkers
            .Where(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase))
            .ToList();
        checks.Add(Check("no-prompt-fragments", fragments.Count == 0, fragments.Count == 0 ? null : $"leaked prompt key(s): {string.Join(", ", fragments)}"));

        var leakedIds = seedItemIds
            .Where(id => text.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase))
            .Select(id => id.ToString())
            .ToList();
        if (GuidPattern.IsMatch(text))
            leakedIds.Add("unknown-guid");
        checks.Add(Check("no-item-ids", leakedIds.Count == 0, leakedIds.Count == 0 ? null : $"item id(s) leaked: {string.Join(", ", leakedIds)}"));

        if (scenario.Expect.MustMentionAny is { Count: > 0 } mustMention)
        {
            var found = mustMention.Where(phrase => text.Contains(phrase, StringComparison.OrdinalIgnoreCase)).ToList();
            checks.Add(Check("mentions-required", found.Count > 0, found.Count > 0 ? null : $"none of [{string.Join(", ", mustMention)}] mentioned"));
        }

        if (scenario.Expect.MustNotMentionAny is { Count: > 0 } forbidden)
        {
            var present = forbidden.Where(phrase => ContainsUnnegated(text, phrase)).ToList();
            checks.Add(Check("avoids-forbidden", present.Count == 0, present.Count == 0 ? null : $"should not mention: {string.Join(", ", present)}"));
        }

        if (scenario.Expect.Language is { Length: > 0 } language)
        {
            var guess = LanguageDetector.Guess(text);
            checks.Add(Check("language", string.Equals(guess, language, StringComparison.OrdinalIgnoreCase), $"expected {language}, detected {guess}"));
        }

        if (scenario.Expect.Busy is { } expectedBusy)
            checks.Add(Check("contract-busy-flag", sample.IsBusy == expectedBusy, $"expected busy={expectedBusy}, got {sample.IsBusy}"));

        checks.Add(Check("contract-total-open", sample.TotalOpen == scenario.Seed.Count, $"expected {scenario.Seed.Count}, got {sample.TotalOpen}"));

        var expectedCount = Math.Min(DayOverviewBuilder.MaxItems, scenario.Seed.Count);
        checks.Add(Check("contract-sampled-count", sample.Items.Count == expectedCount, $"expected {expectedCount}, got {sample.Items.Count}"));

        var expectedTitles = scenario.Seed
            .OrderBy(seed => seed.DueInHours)
            .Take(DayOverviewBuilder.MaxItems)
            .Select(seed => seed.Title)
            .ToList();
        var actualTitles = sample.Items.Select(item => item.Title).ToList();
        checks.Add(Check(
            "contract-oldest-first",
            actualTitles.SequenceEqual(expectedTitles),
            $"expected [{string.Join(" | ", expectedTitles)}], got [{string.Join(" | ", actualTitles)}]"));

        return checks;
    }

    private static readonly Regex DecimalDots = new(@"(\d)\.(\d)", RegexOptions.Compiled);

    private static readonly Regex SentenceSplit = new(@"[.!?…]+[\s""')\]]*", RegexOptions.Compiled);

    /// <summary>
    /// Sentence splitter heuristic (eval-plan.md §3.4): terminal punctuation followed by
    /// whitespace or end-of-text. Dots inside decimals ("7.2") are not boundaries.
    /// Abbreviations may over-count; acceptable for a budget check.
    /// </summary>
    public static int CountSentences(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var decimalsProtected = DecimalDots.Replace(text, "$1§$2");
        return SentenceSplit.Split(decimalsProtected).Where(part => part.Trim().Length > 0).Count();
    }

    private static readonly Regex WordPattern = new(@"[a-zäöüß']+", RegexOptions.Compiled);

    private static readonly string[] Negations = ["not", "no", "non", "nothing", "nein", "nicht", "gar"];

    /// <summary>
    /// Finds <paramref name="phrase"/> unless every occurrence is negated
    /// ("not busy", "not marked as busy", "n't a busy day", "nicht besetzt") —
    /// a denial of the phrase is not a mention of it.
    /// </summary>
    private static bool ContainsUnnegated(string text, string phrase)
    {
        var lower = text.ToLowerInvariant();
        var p = phrase.ToLowerInvariant();
        var idx = 0;
        while ((idx = lower.IndexOf(p, idx, StringComparison.Ordinal)) >= 0)
        {
            if (!IsNegated(lower, idx))
                return true;
            idx += p.Length;
        }

        return false;
    }

    /// <summary>
    /// Negated when a negator appears among the three words before the match —
    /// "not busy", "not marked as busy", "nothing marked as busy".
    /// </summary>
    private static bool IsNegated(string lower, int pos)
        => WordPattern.Matches(lower[..pos])
            .TakeLast(3)
            .Any(m => Negations.Contains(m.Value) || m.Value.EndsWith("'t", StringComparison.Ordinal));

    private static HardCheckResult Check(string name, bool passed, string? detail)
        => new(name, passed, passed ? null : detail);
}

/// <summary>
/// Minimal en/de detector (eval-plan.md §3.4: "basic locale detection").
/// Word-root matching at word start, so inflections count ("offene" → "offen").
/// </summary>
public static class LanguageDetector
{
    private static readonly string[] GermanRoots =
    [
        "der", "die", "und", "ein", "eine", "einen", "einem", "für", "sind", "haben",
        "kein", "keine", "heute", "deine", "deinen", "dein", "tag", "termin", "termine",
        "liste", "aufgabe", "aufgaben", "offen", "alles", "klar", "noch", "muss", "wird",
        "über", "mit", "dir", "dich", "wenig", "viele",
    ];

    private static readonly string[] EnglishRoots =
    [
        "the", "your", "you", "have", "has", "no", "day", "days", "task", "tasks", "today",
        "there", "is", "are", "all", "clear", "open", "plan", "ahead", "list", "one",
        "two", "three", "four", "five",
    ];

    public static string Guess(string text)
    {
        var de = CountRoots(text, GermanRoots);
        var en = CountRoots(text, EnglishRoots);
        if (de >= 2 && de >= en)
            return "de";
        if (en >= 2)
            return "en";

        return Regex.IsMatch(text, "[äöüÄÖÜß]") ? "de" : "en";
    }

    private static int CountRoots(string text, string[] roots)
    {
        var lower = text.ToLowerInvariant();
        var count = 0;
        foreach (var root in roots)
        {
            if (Regex.IsMatch(lower, $"(^|\\s){Regex.Escape(root)}"))
                count++;
        }

        return count;
    }
}
