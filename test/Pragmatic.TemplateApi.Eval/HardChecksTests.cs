using Pragmatic.TemplateApi.Core;
using Shouldly;

namespace Pragmatic.TemplateApi.Eval;

/// <summary>
/// Deterministic tests for the hard-check heuristics — run without an LLM.
/// </summary>
[Trait("category", "eval")]
public class HardChecksTests
{
    [Theory]
    [InlineData("One sentence here. And a second one.", 2)]
    [InlineData("First. Second. Third. Fourth.", 4)]
    [InlineData("No punctuation at all", 1)]
    public void SentenceCounterSplitsOnTerminalPunctuation(string text, int expected)
        => HardChecks.CountSentences(text).ShouldBe(expected);

    [Fact]
    public void SentenceCounterIgnoresDecimalPoints()
    {
        var text = "The client delay is covered by contract clause 7.2. Wrap it up today. Then move on to the next item.";

        HardChecks.CountSentences(text).ShouldBe(3);
    }

    [Fact]
    public void NegatedForbiddenPhraseIsNotAMention()
    {
        var scenario = ScenarioWithForbidden(["busy"]);

        Evaluate(scenario, "You have two tasks, and you are not busy at all.")["avoids-forbidden"].ShouldBeTrue();
        Evaluate(scenario, "You are not marked as busy today.")["avoids-forbidden"].ShouldBeTrue();
        Evaluate(scenario, "With nothing marked as busy, it is a light day.")["avoids-forbidden"].ShouldBeTrue();
        Evaluate(scenario, "You have a busy day with two tasks.")["avoids-forbidden"].ShouldBeFalse();
    }

    [Fact]
    public void UnnegatedForbiddenPhraseIsAMention()
    {
        var scenario = ScenarioWithForbidden(["busy"]);

        Evaluate(scenario, "It looks like a busy day ahead.")["avoids-forbidden"].ShouldBeFalse();
    }

    [Fact]
    public void LeakedItemGuidIsCaught()
    {
        var scenario = new Scenario("t", null, [new ScenarioSeed("Call the bank", null, 2)], new ScenarioExpect(false, null, null, "en"));
        var sample = DayOverviewBuilder.SelectSample(scenario.ToRecords(DateTimeOffset.UtcNow));
        var leakedId = Guid.NewGuid();

        var checks = HardChecks.Evaluate(scenario, sample, $"You have task {leakedId} to handle today.", [leakedId]);

        checks.Single(c => c.Name == "no-item-ids").Passed.ShouldBeFalse();
    }

    [Fact]
    public void LanguageDetectorDetectsGermanAndEnglish()
    {
        LanguageDetector.Guess("Deine Aufgaben für heute sind überschaubar: ein Termin und die Einkaufsliste.").ShouldBe("de");
        LanguageDetector.Guess("You have three open tasks today, a manageable day.").ShouldBe("en");
    }

    private static Scenario ScenarioWithForbidden(string[] forbidden)
        => new("t", null, [new ScenarioSeed("Call the bank", null, 2)], new ScenarioExpect(false, null, forbidden, "en"));

    private static Dictionary<string, bool> Evaluate(Scenario scenario, string overview)
    {
        var records = scenario.ToRecords(DateTimeOffset.UtcNow);
        var sample = DayOverviewBuilder.SelectSample(records);
        return HardChecks.Evaluate(scenario, sample, overview, records.Select(r => r.ItemId).ToList())
            .ToDictionary(check => check.Name, check => check.Passed);
    }
}
