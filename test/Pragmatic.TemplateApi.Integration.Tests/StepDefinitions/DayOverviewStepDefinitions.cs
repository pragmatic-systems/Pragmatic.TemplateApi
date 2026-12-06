using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Pragmatic.TemplateApi.Core;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Database;
using Pragmatic.TemplateApi.Integration.Tests.Infrastructure;
using Reqnroll;
using Shouldly;

namespace Pragmatic.TemplateApi.Integration.Tests.StepDefinitions;

[Binding]
public sealed class DayOverviewStepDefinitions
{
    private readonly TestContext _testContext;
    private readonly TestRuntime _testRuntime;

    public DayOverviewStepDefinitions(TestContext testContext, TestRuntime testRuntime)
    {
        _testContext = testContext;
        _testRuntime = testRuntime;
    }

    // The shared Postgres instance accumulates rows across scenarios, and the day
    // overview asserts exact counts, so every scenario starts from an empty list.
    [BeforeScenario]
    public void ClearExistingTodoItems()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_testRuntime.GetPostgresConnectionString())
            .Options;

        using var context = new ApplicationDbContext(options);
        context.TodoRecords.RemoveRange(context.TodoRecords);
        context.SaveChanges();
    }

    [When("We create {int} tasks? with increasing due dates")]
    public async Task WeCreateNTasksWithIncreasingDueDates(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            var payload = new
            {
                Title = $"Task {i}",
                Description = $"Details for task {i}",
                DueDate = DateTime.Today.AddDays(i),
            };

            await _testContext.PostAsJsonAsync("todo-list/v1", payload);
            _testContext.LastResponse.EnsureSuccessStatusCode();
        }
    }

    [When("We request the day overview")]
    public Task WeRequestTheDayOverview()
        => _testContext.RequestDayOverviewAsync();

    [When("We request the day overview while the LLM service fails")]
    public Task WeRequestTheDayOverviewWhileTheLlmServiceFails()
        => _testContext.RequestDayOverviewWhileLlmFailsAsync();

    [Then("The overview should flag a busy day")]
    public void TheOverviewShouldFlagABusyDay()
    {
        _testContext.DayOverview.ShouldNotBeNull();
        _testContext.DayOverview.IsBusy.ShouldBeTrue();
    }

    [Then("The overview should not flag a busy day")]
    public void TheOverviewShouldNotFlagABusyDay()
    {
        _testContext.DayOverview.ShouldNotBeNull();
        _testContext.DayOverview.IsBusy.ShouldBeFalse();
    }

    [Then("The overview should contain the LLM summary")]
    public void TheOverviewShouldContainTheLlmSummary()
    {
        _testContext.DayOverview.ShouldNotBeNull();
        _testContext.DayOverview.Overview.ShouldBe(LlmTestStubs.DefaultContent);
    }

    [Then("The response should report {int} open tasks")]
    public void TheResponseShouldReportNOpenTasks(int count)
    {
        _testContext.DayOverview.ShouldNotBeNull();
        _testContext.DayOverview.TotalOpen.ShouldBe(count);
        _testContext.DayOverview.ItemsIncluded.ShouldBe(Math.Min(DayOverviewBuilder.MaxItems, count));
    }

    [Then("The LLM should have received exactly {int} todo items")]
    public async Task TheLlmShouldHaveReceivedNTodoItems(int count)
    {
        var prompt = (await _testContext.GetLlmUserPromptAsync())!;
        prompt["items"]!.AsArray().Count().ShouldBe(count);
    }

    [Then("The LLM should have received the {int} oldest tasks")]
    public async Task TheLlmShouldHaveReceivedNOldestTasks(int count)
    {
        var prompt = (await _testContext.GetLlmUserPromptAsync())!;
        prompt["items"]!.AsArray()
            .Select(n => n!["title"]!.GetValue<string>())
            .ShouldBe(Enumerable.Range(1, count).Select(i => $"Task {i}"));
    }

    [Then("The LLM should not have received task '(.*)'")]
    public async Task TheLlmShouldNotHaveReceivedTask(string title)
    {
        var prompt = (await _testContext.GetLlmUserPromptAsync())!;
        prompt["items"]!.AsArray()
            .Select(n => n!["title"]!.GetValue<string>())
            .ShouldNotContain(title);
    }

    [Then("The response should be 503 Service Unavailable")]
    public void TheResponseShouldBe503ServiceUnavailable()
    {
        _testContext.LastResponse.ShouldNotBeNull();
        _testContext.LastResponse.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Then("The response should explain the LLM service is unavailable")]
    public async Task TheResponseShouldExplainTheLlmServiceIsUnavailable()
    {
        var body = await _testContext.LastResponse!.Content.ReadAsStringAsync();
        body.ShouldContain("LLM service");
    }
}
