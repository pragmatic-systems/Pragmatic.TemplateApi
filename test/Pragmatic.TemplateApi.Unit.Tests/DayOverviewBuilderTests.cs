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

    [Fact]
    public void TaskListHashIsDeterministic()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };

        DayOverviewBuilder.ComputeTaskListHash(ids).ShouldBe(DayOverviewBuilder.ComputeTaskListHash(ids));
    }

    [Fact]
    public void TaskListHashIsOrderInsensitive()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var shuffled = ids.OrderBy(_ => Guid.NewGuid()).ToArray();

        DayOverviewBuilder.ComputeTaskListHash(ids).ShouldBe(DayOverviewBuilder.ComputeTaskListHash(shuffled));
    }

    [Fact]
    public void TaskListHashChangesWhenTheSetChanges()
    {
        var baseIds = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var extendedIds = baseIds.Append(Guid.NewGuid()).ToArray();
        var reducedIds = baseIds.Take(1).ToArray();

        DayOverviewBuilder.ComputeTaskListHash(baseIds).ShouldNotBe(DayOverviewBuilder.ComputeTaskListHash(extendedIds));
        DayOverviewBuilder.ComputeTaskListHash(baseIds).ShouldNotBe(DayOverviewBuilder.ComputeTaskListHash(reducedIds));
    }

    [Fact]
    public void TaskListHashIgnoresDuplicates()
    {
        var id = Guid.NewGuid();

        DayOverviewBuilder.ComputeTaskListHash(new[] { id, id }).ShouldBe(DayOverviewBuilder.ComputeTaskListHash(new[] { id }));
    }

    [Fact]
    public void TaskListHashIs64LowercaseHexCharacters()
    {
        var hash = DayOverviewBuilder.ComputeTaskListHash(new[] { Guid.NewGuid() });

        hash.Length.ShouldBe(64);
        hash.ShouldMatch("^([0-9a-f]{64})$");
    }
}
