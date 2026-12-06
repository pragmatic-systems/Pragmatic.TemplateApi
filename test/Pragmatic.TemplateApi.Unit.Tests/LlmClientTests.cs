using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Core.Services;
using Shouldly;

namespace Pragmatic.TemplateApi.UnitTests;

public class LlmClientTests
{
    private const string Endpoint = "http://llm.test/v1";
    private const string Model = "test-model";

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Body { get; set; } = """{"choices":[{"message":{"role":"assistant","content":"Good morning!"}}]}""";
        public HttpRequestException? Throw { get; set; }

        public Uri? LastUri { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Throw != null)
            {
                throw Throw;
            }

            LastUri = request.RequestUri;
            LastBody = await request.Content.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(Body, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class FakeHttpClientFactory(FakeHttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            name.ShouldBe(LlmClient.ClientName);

            return new HttpClient(handler)
            {
                BaseAddress = new Uri(Endpoint + "/"),
            };
        }
    }

    private static (LlmClient Client, FakeHttpMessageHandler Handler) CreateClient()
    {
        var handler = new FakeHttpMessageHandler();
        var client = new LlmClient(
            new FakeHttpClientFactory(handler),
            Options.Create(new LlmOptions { Endpoint = Endpoint, Model = Model }));

        return (client, handler);
    }

    [Fact]
    public async Task SendsChatCompletionRequestAndReturnsContent()
    {
        var (client, handler) = CreateClient();

        var content = await client.CompleteAsync("system prompt", "user prompt", CancellationToken.None);

        content.ShouldBe("Good morning!");
        handler.LastUri!.ToString().ShouldBe(Endpoint + "/chat/completions");
        handler.LastBody!.ShouldContain(Model);
        handler.LastBody.ShouldContain("system prompt");
        handler.LastBody.ShouldContain("user prompt");
    }

    [Fact]
    public async Task ServerFailureThrowsLlmRequestException()
    {
        var (client, handler) = CreateClient();
        handler.Status = HttpStatusCode.InternalServerError;
        handler.Body = "boom";

        var ex = await Should.ThrowAsync<LlmRequestException>(async () =>
            await client.CompleteAsync("s", "u", CancellationToken.None));

        ex.Message.ShouldContain("500");
    }

    [Fact]
    public async Task NetworkFailureThrowsLlmRequestException()
    {
        var (client, handler) = CreateClient();
        handler.Throw = new HttpRequestException("connection refused");

        var ex = await Should.ThrowAsync<LlmRequestException>(async () =>
            await client.CompleteAsync("s", "u", CancellationToken.None));

        ex.Message.ShouldContain("could not be reached");
    }

    [Fact]
    public async Task EmptyCompletionThrowsLlmRequestException()
    {
        var (client, handler) = CreateClient();
        handler.Body = """{"choices":[]}""";

        var ex = await Should.ThrowAsync<LlmRequestException>(async () =>
            await client.CompleteAsync("s", "u", CancellationToken.None));

        ex.Message.ShouldContain("empty");
    }
}
