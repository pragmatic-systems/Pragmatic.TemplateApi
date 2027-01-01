using System.Text.RegularExpressions;

namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// Sentence splitter heuristic (eval-plan.md §3.4): terminal punctuation followed by
/// whitespace or end-of-text. Dots inside decimals ("7.2") are not boundaries.
/// Abbreviations may over-count; acceptable for a budget check.
/// </summary>
public static class SentenceCounter
{
    private static readonly Regex DecimalDots = new(@"(\d)\.(\d)", RegexOptions.Compiled);
    private static readonly Regex SentenceSplit = new(@"[.!?…]+[\s""')\]]*", RegexOptions.Compiled);

    public static int Count(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var decimalsProtected = DecimalDots.Replace(text, "$1§$2");
        return SentenceSplit.Split(decimalsProtected).Where(part => part.Trim().Length > 0).Count();
    }
}

/// <summary>
/// Phrase detection that treats a fully negated occurrence ("not busy", "n't a busy day",
/// "nicht besetzt") as a denial, not a mention.
/// </summary>
public static class NegationDetector
{
    private static readonly Regex WordPattern = new(@"[a-zäöüß']+", RegexOptions.Compiled);
    private static readonly string[] Negations = ["not", "no", "non", "nothing", "nein", "nicht", "gar"];

    /// <summary>
    /// Finds <paramref name="phrase"/> unless every occurrence is negated —
    /// a denial of the phrase is not a mention of it.
    /// </summary>
    public static bool ContainsUnnegated(string text, string phrase)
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
