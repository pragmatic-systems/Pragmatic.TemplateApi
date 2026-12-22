using Polly;
using Pragmatic.TemplateApi.Integration.Tests.Infrastructure;
using Reqnroll;

namespace Pragmatic.TemplateApi.Integration.Tests.StepDefinitions;

[Binding]
public sealed class DeadLetterStepDefinitions
{
    private readonly TestRuntime _testRuntime;
    private readonly TestContext _testContext;

    public DeadLetterStepDefinitions(
        TestRuntime testRuntime,
        TestContext testContext)
    {
        _testRuntime = testRuntime;
        _testContext = testContext;
    }

    [When("We publish a poison todo item to the queue")]
    public Task WePublishAPoisonTodoItemToTheQueue()
    {
        return _testContext.PublishPoisonTodoItemToQueue();
    }

    [Then("The dead letter queue should contain the poison message")]
    public async Task TheDeadLetterQueueShouldContainThePoisonMessage()
    {
        await Policy
            .Handle<Exception>()
            .WaitAndRetryAsync(
                Enumerable.Range(0, 15)
                    .Select(i => TimeSpan.FromSeconds(1)))
            .ExecuteAsync(async () =>
            {
                var queue = await _testRuntime.FetchDeadLetterQueue();

                var payload = queue
                    .FirstOrDefault(p => p.Contains(_testContext.PoisonTodoDescription))
                    ?? throw new InvalidOperationException(
                        $"Dead letter queue does not contain a message with description '{_testContext.PoisonTodoDescription}'.");

                _testRuntime.PurgeFromDLQ(payload);
            });
    }

    [Then("The result does not contain the poison todo item")]
    public void TheResultDoesNotContainThePoisonTodoItem()
    {
        var match = _testContext.TodoList?
            .SingleOrDefault(i => i.Description == _testContext.PoisonTodoDescription);

        ((object?)match).ShouldBeNull();
    }
}
