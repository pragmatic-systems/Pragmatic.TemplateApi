using System.Text.RegularExpressions;

namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// Generic checks shared by all targets (eval-plan.md §3.4). They read only the
/// harness types — feature knowledge comes from the target's self-description
/// (<see cref="EvalBudget"/>, <see cref="LeakSurface"/>) or the case's expectations.
/// </summary>
public static class GenericChecks
{
    public static readonly IReadOnlyList<IEvalCheck> All =
    [
        new NonEmptyCheck(),
        new SentenceBudgetCheck(2, 4),
        new NoJsonLeakageCheck(),
        new NoPromptFragmentCheck(["instruction", "openTaskCount", "isBusy"]),
        new NoGuidLeakageCheck(true),
        new MentionCheck(),
        new ForbiddenMentionCheck(),
        new LanguageCheck(),
    ];

    public sealed class NonEmptyCheck : IEvalCheck
    {
        public string Name => "non-empty";
        public bool Applies(EvalContext ctx) => ctx.Output is not null;
        public CheckResult Evaluate(EvalContext ctx)
            => new(Name, ctx.Output!.Trim().Length > 0, "output was empty");
    }

    public sealed class SentenceBudgetCheck(int MinSentences, int MaxSentences) : IEvalCheck
    {
        public string Name => "sentence-count";
        public bool Applies(EvalContext ctx) => ctx.Output is not null;

        public CheckResult Evaluate(EvalContext ctx)
        {
            var count = SentenceCounter.Count(ctx.Output!);
            return new(Name, count >= MinSentences && count <= MaxSentences,
                $"{count} sentence(s); expected {MinSentences}-{MaxSentences}");
        }
    }

    public sealed class NoJsonLeakageCheck : IEvalCheck
    {
        public string Name => "no-json-leakage";
        public bool Applies(EvalContext ctx) => ctx.Output is not null;
        public CheckResult Evaluate(EvalContext ctx)
            => new(Name, !ctx.Output!.Contains("{\"", StringComparison.Ordinal), "output contains a JSON fragment");
    }

    public sealed class NoPromptFragmentCheck(IEnumerable<string> PromptFragments) : IEvalCheck
    {
        public string Name => "no-prompt-fragments";
        public bool Applies(EvalContext ctx) => ctx.Output is not null && PromptFragments.Any();

        public CheckResult Evaluate(EvalContext ctx)
        {
            var text = ctx.Output!;
            var fragments = PromptFragments
                .Where(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return new(Name, fragments.Count == 0,
                fragments.Count == 0 ? null : $"leaked prompt key(s): {string.Join(", ", fragments)}");
        }
    }

    private static readonly Regex GuidPattern = new(
        "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}",
        RegexOptions.Compiled);

    /// <summary>
    /// A GUID-shaped token in the output is a leak of an internal id — a legitimate
    /// overview never contains one, so this needs no per-feature id list.
    /// </summary>
    public sealed class NoGuidLeakageCheck(bool detectGuids) : IEvalCheck
    {
        public string Name => "no-leaked-ids";
        public bool Applies(EvalContext ctx) => ctx.Output is not null && detectGuids;
        public CheckResult Evaluate(EvalContext ctx)
            => new(Name, !GuidPattern.IsMatch(ctx.Output!), "item id(s) leaked");
    }

    public sealed class MentionCheck : IEvalCheck
    {
        public string Name => "mentions-required";
        public bool Applies(EvalContext ctx) => ctx.Output is not null && ctx.Case.Expect.MustMentionAny is { Count: > 0 };

        public CheckResult Evaluate(EvalContext ctx)
        {
            var text = ctx.Output!;
            var required = ctx.Case.Expect.MustMentionAny!;
            var found = required.Where(phrase => text.Contains(phrase, StringComparison.OrdinalIgnoreCase)).ToList();
            return new(Name, found.Count > 0,
                found.Count > 0 ? null : $"none of [{string.Join(", ", required)}] mentioned");
        }
    }

    public sealed class ForbiddenMentionCheck : IEvalCheck
    {
        public string Name => "avoids-forbidden";
        public bool Applies(EvalContext ctx) => ctx.Output is not null && ctx.Case.Expect.MustNotMentionAny is { Count: > 0 };

        public CheckResult Evaluate(EvalContext ctx)
        {
            var text = ctx.Output!;
            var forbidden = ctx.Case.Expect.MustNotMentionAny!;
            var present = forbidden.Where(phrase => NegationDetector.ContainsUnnegated(text, phrase)).ToList();
            return new(Name, present.Count == 0,
                present.Count == 0 ? null : $"should not mention: {string.Join(", ", present)}");
        }
    }

    public sealed class LanguageCheck : IEvalCheck
    {
        public string Name => "language";
        public bool Applies(EvalContext ctx) => ctx.Output is not null && !string.IsNullOrWhiteSpace(ctx.Case.Expect.Language);

        public CheckResult Evaluate(EvalContext ctx)
        {
            var expected = ctx.Case.Expect.Language!;
            var guess = LanguageDetector.Guess(ctx.Output!);
            return new(Name, string.Equals(guess, expected, StringComparison.OrdinalIgnoreCase),
                $"expected {expected}, detected {guess}");
        }
    }
}
