using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Polly;
using Pragmatic.TemplateApi.Core.Messages;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Integration.Tests.Infrastructure.Auth;
using Pragmatic.TemplateApi.Provisioning;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using WireMock.Net.Testcontainers;

namespace Pragmatic.TemplateApi.Integration.Tests.Infrastructure;

public class TestRuntime : IAsyncDisposable
{
    public WireMockContainer? WireMockContainer { get; private set; }

    public WiremockConfigurationClient? WiremockAdmin { get; private set; }

    public PostgreSqlContainer? PostgresContainer { get; private set; }

    public IContainer? RustFsContainer { get; private set; }

    public RabbitMqContainer? RabbitMqContainer { get; private set; }

    public WebApplicationFactory<Api.Program>? SubjectApi { get; private set; }

    public WebApplicationFactory<Worker.Program>? SubjectWorker { get; private set; }

    public WebApplicationFactory<Consumer.Program>? SubjectConsumer { get; private set; }

    /// <summary>
    /// Certificate used for signing the JWT used by the API.
    /// </summary>
    public PemCertificate? SigningCertificate { get; private set; }

    public string? AuthServer { get; private set; }

    public WebApplicationFactory<Api.Program> GetSubjectApi()
        => SubjectApi ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before using the subject API.");

    public WebApplicationFactory<Consumer.Program> GetSubjectConsumer()
        => SubjectConsumer ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before using the subject consumer.");

    public WebApplicationFactory<Worker.Program> GetSubjectWorker()
        => SubjectWorker ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before using the subject worker.");

    public string GetAuthServer()
        => AuthServer ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before getting JwtIssuer.");

    public PemCertificate GetSigningCertificate()
        => SigningCertificate ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before getting SigningCertificate.");

    public async ValueTask DisposeAsync()
    {
        if (WireMockContainer != null)
            await WireMockContainer.DisposeAsync();

        WiremockAdmin = null;

        if (PostgresContainer != null)
            await PostgresContainer.DisposeAsync();

        if (RustFsContainer != null)
            await RustFsContainer.DisposeAsync();

        if (RabbitMqContainer != null)
            await RabbitMqContainer.DisposeAsync();

        if (SubjectApi != null)
            await SubjectApi.DisposeAsync();

        if (SubjectWorker != null)
            await SubjectWorker.DisposeAsync();

        if (SubjectConsumer != null)
            await SubjectConsumer.DisposeAsync();

        GC.SuppressFinalize(this);
    }

    public async Task InitializeAsync()
    {
        // Configure Postgres
        var postgresContainer = new PostgreSqlBuilder("postgres:15.1")
            .WithAutoRemove(true)
            .Build();
        PostgresContainer = postgresContainer;

        // Configure Wiremock
        var wireMockContainer = new WireMockContainerBuilder()
            .WithImage("sheyenrath/wiremock.net-alpine:2.14.0")
            .WithAutoRemove(true)
            .Build();
        WireMockContainer = wireMockContainer;

        // Configure RustFS (S3 object store; S3 API on port 9000).
        // The image pre-creates /data (owned by its UID 10001 user) and defaults to it as the sole volume.
        const string rustFsImage = "rustfs/rustfs:1.0.3";
        var rustFsContainer = new ContainerBuilder(rustFsImage)
            .WithPortBinding(9000, true)
            .WithEnvironment("RUSTFS_ACCESS_KEY", "admin")
            .WithEnvironment("RUSTFS_SECRET_KEY", "secret")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(9000))
            .WithAutoRemove(true)
            .Build();
        RustFsContainer = rustFsContainer;

        // Configure RabbitMQ - the repo's canonical definitions file is imported into the broker after start.
        var rabbitMqContainer = new RabbitMqBuilder("rabbitmq:4.1-management")
            .WithUsername("local")
            .WithPassword("local")
            .WithPortBinding("", "15672") // management API (random host port), used to import the definitions
            .WithAutoRemove(true)
            .Build();
        RabbitMqContainer = rabbitMqContainer;

        await postgresContainer.StartAsync();
        await wireMockContainer.StartAsync();
        await rustFsContainer.StartAsync();
        await rabbitMqContainer.StartAsync();

        await ImportRabbitDefinitions(rabbitMqContainer);

        // The apps no longer self-provision - run the same steps the external provisioner does.
        await ProvisionInfrastructureAsync(postgresContainer, rustFsContainer);

        // Create SSL Certificate
        SigningCertificate = PemCertificate.Create();

        // Get JWT Issuer
        var jwtIssuer = wireMockContainer.GetPublicUrl().TrimEnd('/');
        AuthServer = jwtIssuer;

        SubjectApi = ConfigureSubjectApi(postgresContainer, rustFsContainer);
        SubjectWorker = ConfigureSubjectWorker(postgresContainer, rustFsContainer);
        SubjectConsumer = ConfigureSubjectConsumer(postgresContainer, rabbitMqContainer);

        SubjectWorker.CreateClient();
        SubjectConsumer.CreateClient();

        var wiremockAdmin = new WiremockConfigurationClient(WireMockContainer.CreateWireMockAdminClient());
        await wiremockAdmin.ConfigureOIDCWellKnown(jwtIssuer);
        await wiremockAdmin.ConfigureLlmChatCompletions(HttpStatusCode.OK, LlmTestStubs.DefaultResponse);

        WiremockAdmin = wiremockAdmin;
    }

    /// <summary>
    /// Restores the LLM stub to a successful 200 response and clears the captured request log.
    /// </summary>
    public async Task RestoreLlmSuccess()
    {
        var admin = WiremockAdmin ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before using the LLM stub.");

        await admin.ConfigureLlmChatCompletions(HttpStatusCode.OK, LlmTestStubs.DefaultResponse);
        await admin.ResetLlmRequestLog();
    }

    /// <summary>
    /// Makes the LLM stub fail with a 500, simulating an unavailable LM Studio instance.
    /// </summary>
    public Task FailLlmService()
    {
        var admin = WiremockAdmin ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before using the LLM stub.");

        return admin.ConfigureLlmChatCompletions(HttpStatusCode.InternalServerError, "LM Studio is unavailable.");
    }

    public Task<List<string>> GetLlmRequestBodiesAsync()
    {
        var admin = WiremockAdmin ?? throw new InvalidOperationException(
            "TestRuntime has not been initialized. Call InitializeAsync() before using the LLM stub.");

        return admin.GetLlmRequestBodiesAsync();
    }

    public string GetPostgresConnectionString()
        => PostgresContainer?.GetConnectionString()
           ?? throw new InvalidOperationException(
               "TestRuntime has not been initialized. Call InitializeAsync() before getting the Postgres connection string.");

    private WebApplicationFactory<Api.Program> ConfigureSubjectApi(PostgreSqlContainer postgresContainer, IContainer rustFsContainer)
    {
        return new WebApplicationFactory<Api.Program>()
            .WithWebHostBuilder(builder =>
            {
                // Override this so we don't inherit any default config.
                builder.UseEnvironment("IntegrationTest");

                // Configure overrides for application
                builder.ConfigureAppConfiguration((c, b) =>
                {
                    var config = new MemoryConfigurationSource();

                    // Override config settings for connection strings / service urls here.
                    config.InitialData = new Dictionary<string, string?>
                    {
                        // Connection Strings
                        { "ConnectionStrings:PostgresDb", postgresContainer.GetConnectionString() },

                        // OIDC
                        { "OpenIdConnect:Audience", TestConstants.Audience },
                        { "OpenIdConnect:Issuer", AuthServer },

                        // MCP Auth
                        { "Mcp:AuthorizationServer", AuthServer },

                        // S3 object storage (RustFS)
                        { "Storage:Endpoint", $"http://{rustFsContainer.Hostname}:{rustFsContainer.GetMappedPublicPort(9000)}" },
                        { "Storage:AccessKeyId", "admin" },
                        { "Storage:SecretAccessKey", "secret" },
                        { "Storage:Region", "us-east-1" },
                        { "Storage:Bucket", "uploads" },

                        // LLM (LM Studio stubbed in WireMock)
                        { "Llm:Endpoint", $"{AuthServer}/v1" },
                        { "Llm:Model", "test-model" },
                        { "Llm:TimeoutSeconds", "30" },
                    };

                    b.Add(config);
                });

                builder.ConfigureTestServices(services =>
                {
                    var config = MockOpenIdConfigurationManagerBuilder.Create(
                        GetAuthServer(),
                        TestConstants.OpenIdConfigUrl,
                        GetSigningCertificate());

                    // We are overriding the OIDC Config provider here.
                    // This supports injecting self signed JWTs.
                    // Without this - we have to configure Wiremock certificates to support HTTPS.
                    services.AddSingleton<IConfigurationManager<OpenIdConnectConfiguration>>(config);
                });

                builder.UseDefaultServiceProvider(o =>
                {
                    // Force validation of DependencyInjection.
                    o.ValidateOnBuild = true;
                });
            });
    }

    /// <summary>
    /// Imports the repo's canonical rabbitmq/definitions.json via (POST /api/definitions).
    /// </summary>
    private static async Task ImportRabbitDefinitions(RabbitMqContainer rabbitMqContainer)
    {
        var definitions = File.ReadAllText(GetRabbitDefinitionsPath());

        using var client = CreateRabbitClient(rabbitMqContainer);
        var content = new StringContent(definitions, Encoding.UTF8, "application/json");

        await Policy
            .Handle<HttpRequestException>()
            .Or<TaskCanceledException>()
            .WaitAndRetryAsync(
                Enumerable.Range(0, 15)
                    .Select(i => TimeSpan.FromSeconds(1)))
            .ExecuteAsync(async () =>
            {
                using var response = await client.PostAsync("definitions", content);
                response.EnsureSuccessStatusCode();
            });
    }

    /// <summary>
    /// Provisions the Postgres schema, Hangfire tables and the S3 bucket by running the
    /// external provisioner's entry point end-to-end, since the apps no longer self-provision.
    /// </summary>
    private static async Task ProvisionInfrastructureAsync(PostgreSqlContainer postgresContainer, IContainer rustFsContainer)
    {
        var environment = new Dictionary<string, string>
        {
            ["DbConnectionString"] = postgresContainer.GetConnectionString(),
            ["StorageEndpoint"] = $"http://{rustFsContainer.Hostname}:{rustFsContainer.GetMappedPublicPort(9000)}",
            ["StorageAccessKeyId"] = "admin",
            ["StorageSecretAccessKey"] = "secret",
            ["StorageRegion"] = "us-east-1",
            ["StorageBucket"] = "uploads",
        };

        var previous = environment.Keys
            .ToDictionary(key => key, key => Environment.GetEnvironmentVariable(key));

        try
        {
            foreach (var (key, value) in environment)
                Environment.SetEnvironmentVariable(key, value);

            var exitCode = await Program.Main(Array.Empty<string>());

            if (exitCode != 0)
                throw new InvalidOperationException($"Provisioning failed with exit code {exitCode}.");
        }
        finally
        {
            foreach (var (key, value) in previous)
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static HttpClient CreateRabbitClient(RabbitMqContainer rabbitMqContainer)
    {
        var client = new HttpClient
        {
            BaseAddress = new Uri($"http://{rabbitMqContainer.Hostname}:{rabbitMqContainer.GetMappedPublicPort(15672)}/api/"), // trailing slash so relative paths resolve under /api
            Timeout = TimeSpan.FromSeconds(10),
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("local:local")));
        return client;
    }

    private static string GetRabbitDefinitionsPath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "rabbitmq", "definitions.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"RabbitMQ definitions file not found at '{path}'. Expected a build-time copy of the repo's rabbitmq/definitions.json.",
                path);
        }

        return path;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private async Task<(IConnection Connection, IChannel Channel)> CreateRabbitChannel()
    {
        var rabbitMqContainer = RabbitMqContainer
            ?? throw new InvalidOperationException(
                "TestRuntime has not been initialized. Call InitializeAsync() before using RabbitMQ.");

        var factory = new ConnectionFactory { Uri = new Uri(rabbitMqContainer.GetConnectionString()) };
        var connection = await factory.CreateConnectionAsync();
        return (connection, await connection.CreateChannelAsync());
    }

    private static ValueTask PublishMessage(IChannel channel, string exchange, string routingKey, InsertTodoMessage message)
        => channel.BasicPublishAsync(
            exchange: exchange,
            routingKey: routingKey,
            body: Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, JsonOptions)));

    /// <summary>
    /// Publishes an <see cref="InsertTodoDto"/> message to the <c>todo-message</c> queue,
    /// acting as an external producer so the Consumer can pick it up and insert it.
    /// </summary>
    public async Task PublishTodoItemToQueue(string title, string description, DateTime dueDate, string userId)
    {
        var (connection, channel) = await CreateRabbitChannel();
        await using (connection)
        await using (channel)
        {
            await PublishMessage(channel, Consumer.RabbitNames.Exchange, Consumer.RabbitNames.Queue, new InsertTodoMessage(title, description, dueDate, userId));
        }
    }

    /// <summary>
    /// Publishes a message with a null title and no user id, which the Consumer's validation rejects,
    /// so it deterministically fails and is dead lettered.
    /// </summary>
    public async Task PublishPoisonTodoItemToQueue(string description, DateTime dueDate)
    {
        var (connection, channel) = await CreateRabbitChannel();
        await using (connection)
        await using (channel)
        {
            await PublishMessage(channel, Consumer.RabbitNames.Exchange, Consumer.RabbitNames.Queue, new InsertTodoMessage(Title: null, Description: description, DueDate: dueDate, UserId: null));
        }
    }

    private readonly object _deadLetterLock = new();
    private readonly List<string> _deadLetterBuffer = new List<string>();

    /// <summary>
    /// Drains the dead letter queue, adds to the memory buffer and returns a snapshot of its contents.
    /// </summary>
    public async Task<IEnumerable<string>> FetchDeadLetterQueue()
    {
        var (connection, channel) = await CreateRabbitChannel();
        await using (connection)
        await using (channel)
        {
            while (await channel.BasicGetAsync(queue: Consumer.RabbitNames.DeadLetterQueue, autoAck: true) is { } result)
            {
                var payload = Encoding.UTF8.GetString(result.Body.ToArray());
                lock (_deadLetterLock)
                {
                    _deadLetterBuffer.Add(payload);
                }
            }
        }

        lock (_deadLetterLock)
        {
            return _deadLetterBuffer.ToArray();
        }
    }

    /// <summary>
    /// Remove an item from the dead letter queue once it has been asserted against.
    /// </summary>
    public void PurgeFromDLQ(string entity)
    {
        lock (_deadLetterLock)
        {
            _deadLetterBuffer.Remove(entity);
        }
    }

    private WebApplicationFactory<Worker.Program> ConfigureSubjectWorker(PostgreSqlContainer postgresContainer, IContainer rustFsContainer)
    {
        return new WebApplicationFactory<Worker.Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("IntegrationTest");

                builder.ConfigureAppConfiguration((c, b) =>
                {
                    var config = new MemoryConfigurationSource();

                    config.InitialData = new Dictionary<string, string?>
                    {
                        { "ConnectionStrings:PostgresDb", postgresContainer.GetConnectionString() },
                        { "Storage:Endpoint", $"http://{rustFsContainer.Hostname}:{rustFsContainer.GetMappedPublicPort(9000)}" },
                        { "Storage:AccessKeyId", "admin" },
                        { "Storage:SecretAccessKey", "secret" },
                        { "Storage:Region", "us-east-1" },
                        { "Storage:Bucket", "uploads" },
                    };

                    b.Add(config);
                });

                builder.UseDefaultServiceProvider(o =>
                {
                    o.ValidateOnBuild = true;
                });
            });
    }

    private static WebApplicationFactory<Consumer.Program> ConfigureSubjectConsumer(PostgreSqlContainer postgresContainer, RabbitMqContainer rabbitMqContainer)
    {
        return new WebApplicationFactory<Consumer.Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("IntegrationTest");

                builder.ConfigureAppConfiguration((c, b) =>
                {
                    var config = new MemoryConfigurationSource();

                    config.InitialData = new Dictionary<string, string?>
                    {
                        { "ConnectionStrings:PostgresDb", postgresContainer.GetConnectionString() },
                        { "RabbitMQ:ConnectionString", rabbitMqContainer.GetConnectionString() },
                    };

                    b.Add(config);
                });

                builder.UseDefaultServiceProvider(o =>
                {
                    o.ValidateOnBuild = true;
                });
            });
    }
}
