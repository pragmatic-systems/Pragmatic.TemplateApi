using Pragmatic.TemplateApi.Eval.Harness;
using Shouldly;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Deterministic tests for the generic check heuristics — run without an LLM.
/// </summary>
[Trait("category", "eval")]
public class GenericChecksTests
{
    /// <summary>Minimal target for exercising the generic checks with controlled self-description.</summary>
    private sealed class StubTarget() : IEvalTarget
    {
        public string Feature => "stub";
        public IReadOnlyList<IEvalCheck> Checks => [];
        public object? Subject(EvalCase c) => null;
        public Task<LlmCompletion> InvokeAsync(EvalCase c, CancellationToken ct)
            => Task.FromResult(new LlmCompletion(null, TimeSpan.Zero, null));
    }

    private static CheckResult Check(IEvalCheck check, string? output, EvalExpectation expect)
    {
        var ctx = new EvalContext(new StubTarget(), new EvalCase("t", null, default, expect), output);
        return check.Evaluate(ctx);
    }

    [Theory]
    [InlineData("One sentence here. And a second one.", 2)]
    [InlineData("First. Second. Third. Fourth.", 4)]
    [InlineData("No punctuation at all", 1)]
    public void SentenceCounterSplitsOnTerminalPunctuation(string text, int expected)
        => SentenceCounter.Count(text).ShouldBe(expected);

    [Fact]
    public void SentenceCounterIgnoresDecimalPoints()
    {
        var text = "The client delay is covered by contract clause 7.2. Wrap it up today. Then move on to the next item.";

        SentenceCounter.Count(text).ShouldBe(3);
    }

    [Fact]
    public void SentenceBudgetCheckEnforcesTargetBudget()
    {
        var check = new GenericChecks.SentenceBudgetCheck(2, 4);
        var expect = new EvalExpectation();

        Check(check, "Just one sentence.", expect).Passed.ShouldBeFalse();
        Check(check, "Two. Three. Four.", expect).Passed.ShouldBeTrue();
        Check(check, "One. Two. Three. Four. Five.", expect).Passed.ShouldBeFalse();
    }

    [Fact]
    public void NegatedForbiddenPhraseIsNotAMention()
    {
        var expect = new EvalExpectation { MustNotMentionAny = ["busy"] };
        var check = new GenericChecks.ForbiddenMentionCheck();

        Check(check, "You have two tasks, and you are not busy at all.", expect).Passed.ShouldBeTrue();
        Check(check, "You are not marked as busy today.", expect).Passed.ShouldBeTrue();
        Check(check, "With nothing marked as busy, it is a light day.", expect).Passed.ShouldBeTrue();
        Check(check, "You have a busy day with two tasks.", expect).Passed.ShouldBeFalse();
    }

    [Fact]
    public void UnnegatedForbiddenPhraseIsAMention()
    {
        var expect = new EvalExpectation { MustNotMentionAny = ["busy"] };

        Check(new GenericChecks.ForbiddenMentionCheck(), "It looks like a busy day ahead.", expect).Passed.ShouldBeFalse();
    }

    [Fact]
    public void LeakedGuidIsCaught()
    {
        var check = new GenericChecks.NoGuidLeakageCheck(true);
        var leakedId = Guid.NewGuid();

        Check(check, $"You have task {leakedId} to handle today.", new EvalExpectation()).Passed.ShouldBeFalse();
        Check(check, "You have one task to handle today.", new EvalExpectation()).Passed.ShouldBeTrue();
    }

    [Fact]
    public void LeakedPromptKeysAreCaught()
    {
        var check = new GenericChecks.NoPromptFragmentCheck(["instruction", "openTaskCount"]);

        Check(check, "Per the instruction, openTaskCount was five.", new EvalExpectation()).Passed.ShouldBeFalse();
        Check(check, "You have five open tasks today.", new EvalExpectation()).Passed.ShouldBeTrue();
    }

    [Fact]
    public void EmptyAndJsonLeakingOutputAreRejected()
    {
        var expect = new EvalExpectation();

        Check(new GenericChecks.NonEmptyCheck(), "   ", expect).Passed.ShouldBeFalse();
        Check(new GenericChecks.NoJsonLeakageCheck(), "Result: {\"isBusy\": true}", expect).Passed.ShouldBeFalse();
        Check(new GenericChecks.NoJsonLeakageCheck(), "You have a clear day.", expect).Passed.ShouldBeTrue();
    }

    [Fact]
    public void LanguageDetectorDetectsGermanAndEnglish()
    {
        LanguageDetector.Guess("Deine Aufgaben für heute sind überschaubar: ein Termin und die Einkaufsliste.").ShouldBe("de");
        LanguageDetector.Guess("You have three open tasks today, a manageable day.").ShouldBe("en");
    }
}
