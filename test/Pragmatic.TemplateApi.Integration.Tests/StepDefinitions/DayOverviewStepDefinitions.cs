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

    public DayOverviewStepDefinitions(TestContext testContext)
    {
        _testContext = testContext;
    }

    [When("We create {int} incremental tasks tagged {string}")]
    public async Task WeCreateNTasksWithIncreasingDueDates(int count, string tag)
    {
        for (var i = 1; i <= count; i++)
        {
            var payload = new
            {
                Title = $"{tag} - {i}",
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

    [Given("We take down the LLM service")]
    public Task WeMakeTheLlmServiceFail()
        => _testContext.FailLlmService();

    [Given("We restore the LLM service")]
    public Task WeRestoreTheLLMService()
        => _testContext.RestoreLlmService();

    [When("We send {int} concurrent day overview requests")]
    public Task WeSendNConcurrentDayOverviewRequests(int count)
        => _testContext.SendConcurrentDayOverviewRequestsAsync(count);

    [Then("We wait for the day overview to be ready")]
    public async Task WeWaitForTheDayOverviewToBeReady()
    {
        var status = await _testContext.WaitForDayOverviewAsync();
        status.ShouldBe(HttpStatusCode.OK);
    }

    [Then("We wait for the day overview to fail")]
    public async Task WeWaitForTheDayOverviewToFail()
    {
        var status = await _testContext.WaitForDayOverviewAsync();
        status.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Then("All concurrent responses should be 202 Accepted")]
    public void AllConcurrentResponsesShouldBe202Accepted()
    {
        _testContext.ConcurrentDayOverviewStatuses.ShouldNotBeNull();
        _testContext.ConcurrentDayOverviewStatuses.ShouldAllBe(status => status == HttpStatusCode.Accepted);
    }

    [Then("The response should be 202 Accepted")]
    public void TheResponseShouldBe202Accepted()
    {
        _testContext.LastResponse.ShouldNotBeNull();
        _testContext.LastResponse.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Then("The LLM should have been called {int} time\\(s\\)")]
    public async Task TheLlmShouldHaveBeenCalledNTimes(int count)
    {
        var bodies = await _testContext.GetLlmUserUserRequestsAsync();
        bodies.Count.ShouldBe(count);
    }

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

    [Then("The LLM should have received the {int} oldest tasks of {string}")]
    public async Task TheLlmShouldHaveReceivedNOldestTasks(int count, string tag)
    {
        var prompt = (await _testContext.GetLlmUserPromptAsync())!;
        prompt["items"]!.AsArray()
            .Select(n => n!["title"]!.GetValue<string>())
            .ShouldBe(Enumerable.Range(1, count).Select(i => $"{tag} - {i}"));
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
