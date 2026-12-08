using System.Net.Http.Json;
using System.Text;
using Newtonsoft.Json;
using Polly;
using Pragmatic.TemplateApi.Database.Model;
using Pragmatic.TemplateApi.Integration.Tests.Infrastructure;
using Reqnroll;

namespace Pragmatic.TemplateApi.Integration.Tests.StepDefinitions;

[Binding]
public sealed class TodoApiFeatureStepDefinitions
{
    private readonly TestContext _testContext;

    public TodoApiFeatureStepDefinitions(
        TestContext testContext)
    {
        _testContext = testContext;
    }

    [When("We create task '(.*)'")]
    public async Task WeCreateATodoItem(string text)
    {
        var payload = new
        {
            Title = text,
            Description = text,
            DueDate = DateTime.Today,
        };

        await _testContext.PostAsJsonAsync("todo-list/v1", payload);
    }

    [Then("The response should contain a new RecordId")]
    public async Task TheResponseShouldContainANewRecordId()
    {
        _testContext.NewTodoItem = await GetLastResponse().Content.ReadFromJsonAsync<TodoRecord>();
        _testContext.NewTodoItem.ShouldNotBeNull();
        _testContext.NewTodoItem.ItemId.ShouldNotBe(Guid.Empty);
    }

    [When("We get our TodoList")]
    public async Task WeGetOurTodoList()
    {
        await _testContext.GetAsync("todo-list/v1");
    }

    [Then("The response should contain a Todo List")]
    public async Task TheResponseShouldContainATodoList()
    {
        _testContext.TodoList = await GetLastResponse().Content.ReadFromJsonAsync<List<TodoRecord>>();
        _testContext.TodoList.ShouldNotBeNull();
    }

    [Then("The result contains the created recordId")]
    public void TheResultsContainsTheCreatedItemId()
    {
        var item = _testContext.NewTodoItem;
        var id = item?.ItemId;

        var match = _testContext.TodoList?
            .SingleOrDefault(i => i.ItemId == id);

        ((object?)match).ShouldNotBeNull();
    }

    [Then("The result contains a todo item titled '(.*)'")]
    public void TheResultContainsATodoItemTitled(string title)
    {
        var match = _testContext.TodoList?.SingleOrDefault(i => i.Title == title);
        ((object?)match).ShouldNotBeNull();
    }

    [Then("The result does not contain a todo item titled '(.*)'")]
    public void TheResultDoesNotContainATodoItemTitled(string title)
    {
        var match = _testContext.TodoList?.SingleOrDefault(i => i.Title == title);
        ((object?)match).ShouldBeNull();
    }

    [When(@"We upload a CSV file with three todo items")]
    public async Task WeUploadACsvFileWithThreeTodoItems()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Buy groceries,Weekly shopping list,2025-12-25");
        sb.AppendLine("Walk the dog,Daily evening walk,");
        sb.AppendLine("Read a book,Finish the current novel,2025-12-31");

        await _testContext.UploadCsvAsync("test-todos.csv", sb.ToString());
    }

    [Then("The response should contain a blob name")]
    public void TheResponseShouldContainABlobName()
    {
        _testContext.UploadedBlobName.ShouldNotBeNull();
        _testContext.UploadedBlobName.ShouldNotBeNullOrEmpty();
    }

    [When("We wait for the background job to complete")]
    public async Task WeWaitForTheBackgroundJobToComplete()
    {
        var initialCount = 0;

        await Policy
            .Handle<HttpRequestException>()
            .Or<Exception>()
            .WaitAndRetryAsync(
                Enumerable.Range(0, 15)
                    .Select(i => TimeSpan.FromSeconds(1)),
                async (outcome, delay, retry, ctx) =>
                {
                    await _testContext.GetAsync("todo-list/v1");
                    _testContext.TodoList = await GetLastResponse().Content.ReadFromJsonAsync<List<TodoRecord>>();
                })
            .ExecuteAsync(async () =>
            {
                if (GetTodoList().Count <= initialCount)
                    throw new InvalidOperationException("CSV import not yet complete");

                return Task.CompletedTask;
            });
    }

    [Then("The response should contain at least {int} todo items")]
    public void TheResponseShouldContainAtLeastNTodoItems(int count)
    {
        _testContext.TodoList.ShouldNotBeNull();
        _testContext.TodoList.Count.ShouldBeGreaterThanOrEqualTo(count);
    }

    [When("We publish a todo item to the queue")]
    public async Task WePublishATodoItemToTheQueue()
    {
        await _testContext.PublishTodoItemToQueue();
    }

    [When("We wait for the queue consumer to insert the item")]
    public async Task WeWaitForTheQueueConsumerToInsertTheItem()
    {
        var title = _testContext.PublishedTodoTitle;

        await Policy
            .Handle<HttpRequestException>()
            .Or<Exception>()
            .WaitAndRetryAsync(
                Enumerable.Range(0, 15)
                    .Select(i => TimeSpan.FromSeconds(1)),
                async (outcome, delay, retry, ctx) =>
                {
                    await _testContext.GetAsync("todo-list/v1");
                    _testContext.TodoList = await GetLastResponse().Content.ReadFromJsonAsync<List<TodoRecord>>();
                })
            .ExecuteAsync(async () =>
            {
                if (GetTodoList().FirstOrDefault(i => i.Title == title) is null)
                    throw new InvalidOperationException("Queue-imported todo item not yet present");

                return Task.CompletedTask;
            });
    }

    [Then("The result contains the published todo item")]
    public void TheResultContainsThePublishedTodoItem()
    {
        var match = _testContext.TodoList?
            .SingleOrDefault(i => i.Title == _testContext.PublishedTodoTitle);

        ((object?)match).ShouldNotBeNull();
    }

    private HttpResponseMessage GetLastResponse()
        => _testContext.LastResponse ?? throw new InvalidOperationException(
            "No API response is available. Make a request before inspecting the response.");

    private List<TodoRecord> GetTodoList()
        => _testContext.TodoList ?? throw new InvalidOperationException(
            "No todo list is available. Fetch the list before inspecting its items.");
}
