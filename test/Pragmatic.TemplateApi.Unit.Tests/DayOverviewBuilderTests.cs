using System.Text.Json.Nodes;
using Pragmatic.TemplateApi.Core;
using Pragmatic.TemplateApi.Database.Model;
using Shouldly;

namespace Pragmatic.TemplateApi.UnitTests;

public class DayOverviewBuilderTests
{
    private static TodoRecord Item(int i, DateTimeOffset due)
        => TodoRecord.Create(Guid.NewGuid(), "test-user", $"Task {i}", $"Details for task {i}", due);

    [Fact]
    public void UsesAllItemsWhenAtOrBelowLimit()
    {
        var sample = DayOverviewBuilder.SelectSample(new[]
        {
            Item(1, DateTimeOffset.UtcNow),
            Item(2, DateTimeOffset.UtcNow.AddDays(1)),
        });

        sample.IsBusy.ShouldBeFalse();
        sample.TotalOpen.ShouldBe(2);
        sample.Items.Count.ShouldBe(2);
    }

    [Fact]
    public void SelectsTheFiveOldestWhenOverLimit()
    {
        var items = Enumerable.Range(1, 7)
            .Select(i => Item(i, DateTimeOffset.UtcNow.AddDays(i)))
            .OrderBy(_ => Guid.NewGuid())
            .ToList();

        var sample = DayOverviewBuilder.SelectSample(items);

        sample.IsBusy.ShouldBeTrue();
        sample.TotalOpen.ShouldBe(7);
        sample.Items.Count.ShouldBe(5);
        sample.Items.Select(i => i.Title).ShouldBe(Enumerable.Range(1, 5).Select(i => $"Task {i}"));
    }

    [Fact]
    public void PromptContainsOnlySampledItemsAndBusyInstruction()
    {
        var items = Enumerable.Range(1, 7).Select(i => Item(i, DateTimeOffset.UtcNow.AddDays(i)));
        var sample = DayOverviewBuilder.SelectSample(items);

        var prompt = JsonNode.Parse(DayOverviewBuilder.BuildUserPrompt(sample))!.AsObject();

        prompt["isBusy"]!.GetValue<bool>().ShouldBeTrue();
        prompt["openTaskCount"]!.GetValue<int>().ShouldBe(7);
        prompt["instruction"]!.GetValue<string>().ShouldContain("busy day");

        var itemsNode = prompt["items"]!.AsArray();
        itemsNode.Count.ShouldBe(5);
        itemsNode.Select(n => n!["title"]!.GetValue<string>()).ShouldBe(Enumerable.Range(1, 5).Select(i => $"Task {i}"));
    }

    [Fact]
    public void PromptHasNoBusyInstructionWhenUnderLimit()
    {
        var sample = DayOverviewBuilder.SelectSample(new[]
        {
            Item(1, DateTimeOffset.UtcNow),
        });

        var prompt = JsonNode.Parse(DayOverviewBuilder.BuildUserPrompt(sample))!.AsObject();

        prompt["isBusy"]!.GetValue<bool>().ShouldBeFalse();
        prompt["instruction"]!.GetValue<string>().ShouldNotContain("busy day");
        prompt["items"]!.AsArray().Count.ShouldBe(1);
    }
}
