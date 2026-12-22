using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Polly;
using Pragmatic.TemplateApi.Api.Auth;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Integration.Tests.Infrastructure;

public class TestContext : IAsyncDisposable
{
    private readonly TestRuntime _testRuntime;

    /// <summary>
    /// This wiremock client is used to handle test scoped endpoint behaviour and is disposed at the end of every run.
    /// </summary>
    public WiremockConfigurationClient TestWiremockAdmin { get; private set; }

    public TestContext(TestRuntime testRuntime)
    {
        _testRuntime = testRuntime;
        TestWiremockAdmin = _testRuntime.GetWiremockClient();
    }

    public TodoRecord? NewTodoItem { get; set; }

    public List<TodoRecord>? TodoList { get; set; }

    public string? UploadedBlobName { get; set; }

    public DayOverviewResult? DayOverview { get; private set; }

    /// <summary>
    /// Status codes of the most recent batch of concurrent day-overview requests.
    /// </summary>
    public IReadOnlyList<HttpStatusCode>? ConcurrentDayOverviewStatuses { get; private set; }

    /// <summary>
    /// Title of the todo item published to the RabbitMQ queue. Stored so it can be matched in the list.
    /// </summary>
    public string PublishedTodoTitle { get; private set; } = string.Empty;

    /// <summary>
    /// Description of the poison message published to the queue. Stored so it can be matched (or not) in the list.
    /// </summary>
    public string PoisonTodoDescription { get; private set; } = string.Empty;

    public Dictionary<string, TestUser> Users { get; private set; } = new Dictionary<string, TestUser>();

    private HttpResponseMessage? _lastResponse;
    public HttpResponseMessage? LastResponse
    {
        get { return _lastResponse; }
        set
        {
            _lastResponse?.Dispose();
            _lastResponse = value;
        }
    }

    /// <summary>
    /// The parsed JSON-RPC response of the last MCP request.
    /// </summary>
    public JsonNode? McpResponse { get; private set; }

    public string? HangfireCookieValue { get; set; }

    public AsyncPolicy RetryPolicy { get; } = Policy
        .Handle<HttpRequestException>()
        .WaitAndRetryAsync(10, i => TimeSpan.FromSeconds(1));

    public TestUser? CurrentUser { get; private set; }

    public async Task GetAsync(string path)
    {
        using var client = _testRuntime.GetSubjectApi().CreateClient();
        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            if (CurrentUser != null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.UserJwt);

            var result = await client.GetAsync(path);
            return result;
        });
    }

    /// <summary>
    /// Issues a GET against the Consumer host (no authentication — its endpoints are not behind OIDC).
    /// </summary>
    public async Task GetConsumerAsync(string path)
    {
        using var client = _testRuntime.GetSubjectConsumer().CreateClient();
        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            var result = await client.GetAsync(path);
            return result;
        });
    }

    /// <summary>
    /// Issues a GET against the Worker host (no authentication — its endpoints are not behind OIDC).
    /// </summary>
    public async Task GetWorkerAsync(string path)
    {
        using var client = _testRuntime.GetSubjectWorker().CreateClient();
        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            var result = await client.GetAsync(path);
            return result;
        });
    }

    /// <summary>
    /// Sends a JSON-RPC 2.0 message to the MCP endpoint (/mcp) using the current user's JWT.
    /// </summary>
    public async Task SendMcpRequestAsync(string method, object? id = null, object? args = null)
    {
        var message = new JsonRpcRequest
        {
            Method = method,
            Id = id,
            Params = args,
        };

        using var client = _testRuntime.GetSubjectApi().CreateClient();
        if (CurrentUser != null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.UserJwt);

        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        LastResponse = await RetryPolicy.ExecuteAsync(async () => await client.PostAsJsonAsync("mcp", message));
    }

    /// <summary>
    /// Parses the last MCP response body into a JSON-RPC message, supporting both
    /// application/json and text/event-stream (SSE) response media types.
    /// </summary>
    public async Task<JsonNode?> ParseMcpResponseAsync()
    {
        var response = LastResponse ?? throw new InvalidOperationException(
            "No MCP response is available. Send an MCP request before inspecting the response.");

        var body = await response.Content.ReadAsStringAsync();
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        JsonNode? parsed = null;

        if (mediaType?.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase) == true)
        {
            // SSE framing: each JSON-RPC message arrives as a 'data:' line; keep the last one carrying an 'id'.
            foreach (var line in body.Split('\n'))
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    continue;

                var payload = trimmed["data:".Length..].Trim();
                if (payload.Length == 0)
                    continue;

                var candidate = JsonNode.Parse(payload);
                if (candidate?["id"] is not null)
                    parsed = candidate;
            }
        }

        McpResponse = parsed;
        return parsed;
    }

    public async Task PostAsJsonAsync<T>(string path, T payload)
    {
        using var client = _testRuntime.GetSubjectApi().CreateClient();
        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            if (CurrentUser != null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.UserJwt);

            var result = await client.PostAsJsonAsync(path, payload);
            return result;
        });
    }

    public void AddUser(string userName)
    {
        var user = new TestUser(userName);
        Users.Add(userName, user);
    }

    public void AddUserClaims(string userName, IEnumerable<Claim> claims)
    {
        Users[userName].Claims.AddRange(claims);
    }

    public void SetCurrentUser(string userName)
    {
        var user = Users[userName];
        CurrentUser = user;
        CurrentUser.BuildJwt(_testRuntime.GetSigningCertificate(), _testRuntime.GetAuthServer());
    }

    public void ClearCurrentUser()
    {
        CurrentUser = null;
    }

    public async Task PostHangfireLoginAsync()
    {
        var noRedirectOptions = new WebApplicationFactoryClientOptions { AllowAutoRedirect = false };

        using var client = _testRuntime.GetSubjectApi().CreateClient(noRedirectOptions);
        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            if (CurrentUser != null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.UserJwt);

            var result = await client.PostAsync("hangfire/login", null);
            return result;
        });
    }

    public async Task GetHangfireDashboardWithCookieAsync(string cookieValue)
    {
        using var client = _testRuntime.GetSubjectApi().CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", $"{HangfireCookieJwtMiddleware.CookieName}={cookieValue}");

        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            var result = await client.GetAsync("hangfire/dashboard");
            return result;
        });
    }

    public async Task PostHangfireLogoutWithCookieAsync(string cookieValue)
    {
        using var client = _testRuntime.GetSubjectApi().CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", $"{HangfireCookieJwtMiddleware.CookieName}={cookieValue}");

        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            var result = await client.PostAsync("hangfire/logout", null);
            return result;
        });
    }

    public async Task UploadCsvAsync(string fileName, string content)
    {
        using var client = _testRuntime.GetSubjectApi().CreateClient();
        if (CurrentUser != null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.UserJwt);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        using var contentStream = new StreamContent(stream);
        contentStream.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");

        using var multipartContent = new MultipartFormDataContent
        {
            { contentStream, "file", fileName },
        };

        LastResponse = await RetryPolicy.ExecuteAsync(async () =>
        {
            return await client.PostAsync("todo-list/v1/upload", multipartContent);
        });

        var result = await LastResponse.Content.ReadFromJsonAsync<CsvUploadResult>();
        if (result != null)
        {
            UploadedBlobName = result.BlobName;
        }
    }

    /// <summary>
    /// Issues GET /todo-list/v1/day-overview as the current user.
    /// Unless disabled, first restores the LLM stub to a successful response and
    /// clears the captured request log, so each scenario starts with a clean capture.
    /// </summary>
    public async Task RequestDayOverviewAsync()
    {
        await SendDayOverviewRequestAsync();
    }

    /// <summary>
    /// Polls GET /todo-list/v1/day-overview as the current user until it reaches a terminal
    /// state (200 Ready or 503 Failed) and returns the final status code.
    /// </summary>
    public async Task<HttpStatusCode> WaitForDayOverviewAsync(TimeSpan? timeout = null)
    {
        timeout ??= TimeSpan.FromSeconds(120);
        var deadline = DateTime.UtcNow + timeout;
        var lastStatus = (HttpStatusCode?)null;

        while (DateTime.UtcNow < deadline)
        {
            lastStatus = await SendDayOverviewRequestAsync();
            if (lastStatus == HttpStatusCode.OK || lastStatus == HttpStatusCode.ServiceUnavailable)
                return lastStatus.Value;

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        throw new TimeoutException(
            $"Day overview did not reach a terminal state within {timeout}. Last status: {lastStatus}.");
    }

    /// <summary>
    /// Issues N day-overview GETs in parallel as the current user (de-dupe probe) and
    /// records their status codes in <see cref="ConcurrentDayOverviewStatuses"/>.
    /// </summary>
    public async Task SendConcurrentDayOverviewRequestsAsync(int count)
    {
        var tasks = Enumerable.Range(0, count)
            .Select(async _ =>
            {
                using var client = _testRuntime.GetSubjectApi().CreateClient();
                if (CurrentUser != null)
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.UserJwt);

                using var response = await client.GetAsync("todo-list/v1/day-overview");
                return response.StatusCode;
            })
            .ToList();

        ConcurrentDayOverviewStatuses = await Task.WhenAll(tasks);
    }

    private async Task<HttpStatusCode> SendDayOverviewRequestAsync()
    {
        using var client = _testRuntime.GetSubjectApi().CreateClient();
        if (CurrentUser != null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.UserJwt);

        LastResponse = await RetryPolicy.ExecuteAsync(async () => await client.GetAsync("todo-list/v1/day-overview"));

        if (LastResponse.IsSuccessStatusCode)
        {
            DayOverview = await LastResponse.Content.ReadFromJsonAsync<DayOverviewResult>();
        }

        return LastResponse.StatusCode;
    }

    /// <summary>
    /// Returns the parsed user prompt (JSON) sent to the LLM stub by the most recent
    /// day-overview request.
    /// </summary>
    public async Task<JsonNode?> GetLlmUserPromptAsync()
    {
        var bodies = await _testRuntime.GetLlmRequestBodiesAsync(CurrentUser.SubjectId);
        bodies.Count.ShouldBe(1, "Expected exactly one captured LLM request");

        var root = JsonNode.Parse(bodies.Single())!.AsObject();
        var messages = root["messages"]!.AsArray().ToList();
        var userContent = messages
            .Single(m => m!["role"]!.GetValue<string>() == "user")["content"]!.GetValue<string>();

        return JsonNode.Parse(userContent)!.AsObject();
    }

    public Task<List<string>> GetLlmUserUserRequestsAsync() =>
        _testRuntime.GetLlmRequestBodiesAsync(CurrentUser.SubjectId);

    /// <summary>
    /// Publishes a todo item to the RabbitMQ <c>todo-message</c> queue with a unique title.
    /// The title is stored in <see cref="PublishedTodoTitle"/> so it can be matched in the list.
    /// </summary>
    public async Task PublishTodoItemToQueue()
    {
        var title = $"Queue-Imported-Task-{Guid.NewGuid():N}";
        PublishedTodoTitle = title;

        var userId = CurrentUser?.SubjectId
            ?? throw new InvalidOperationException("No authenticated user is connected; the queue message requires a user id.");

        await _testRuntime.PublishTodoItemToQueue(
            title,
            "Imported via the RabbitMQ message queue.",
            DateTime.UtcNow.Date.AddDays(1),
            userId);
    }

    /// <summary>
    /// Publishes a poison message (null title) to the RabbitMQ queue.
    /// The Consumer's validation rejects it, so it is dead lettered.
    /// </summary>
    public async Task PublishPoisonTodoItemToQueue()
    {
        PoisonTodoDescription = $"Poison message {Guid.NewGuid():N}";

        await _testRuntime.PublishPoisonTodoItemToQueue(
            PoisonTodoDescription,
            DateTime.UtcNow.Date.AddDays(1));
    }

    public async ValueTask DisposeAsync()
    {
        await TestWiremockAdmin.ClearRequestsAsync();
        GC.SuppressFinalize(this);
    }

    internal Task FailLlmService() =>
        TestWiremockAdmin.ConfigureLlmChatCompletionsForUser(HttpStatusCode.InternalServerError, CurrentUser.SubjectId, string.Empty);

    internal async Task RestoreLlmService() =>
        TestWiremockAdmin.ConfigureLlmChatCompletionsForUser(HttpStatusCode.OK, CurrentUser.SubjectId, LlmTestStubs.DefaultResponse);
}
