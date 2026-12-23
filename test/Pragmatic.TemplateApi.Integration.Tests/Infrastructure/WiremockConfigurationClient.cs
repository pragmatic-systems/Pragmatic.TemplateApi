using System.Net;
using System.Text.Json;
using Pragmatic.TemplateApi.Core.Services;
using Pragmatic.TemplateApi.Integration.Tests.Infrastructure.Auth;
using WireMock.Admin.Mappings;
using WireMock.Client;

namespace Pragmatic.TemplateApi.Integration.Tests.Infrastructure;

/// <summary>
/// Wrapper for configuring Wiremock endpoints.
/// </summary>
public class WiremockConfigurationClient
{
    private IWireMockAdminApi _wireMockAdminApi;

    public WiremockConfigurationClient(IWireMockAdminApi wireMockAdminApi) =>
        _wireMockAdminApi = wireMockAdminApi;

    private static readonly Guid LlmMappingGuid = Guid.NewGuid();
    private static readonly Guid LlmUserMappingGuid = Guid.NewGuid();
    private const string LlmChatCompletionsPath = "/v1/chat/completions";

    /// <summary>
    /// Configures the OIDC Well Known endpoint in wiremock so it returns 200 OK.
    /// This ensures availability for the healthcheck.
    /// </summary>
    /// <returns></returns>
    public async Task<WiremockConfigurationClient> ConfigureOIDCWellKnown(string issuer)
    {
        var discoveryDocument = OpenIdConnectDiscoveryDocumentConfiguration.ForIssuer(issuer);

        var mapping = new MappingModelBuilder()
            .WithRequest(request =>
            {
                request.WithPath("/.well-known/openid-configuration");
            })
            .WithResponse(response =>
            {
                response.WithStatusCode(200);
                response.WithBody(JsonSerializer.Serialize(discoveryDocument));
            })
            .Build();

        await _wireMockAdminApi
            .PostMappingAsync(mapping);

        return this;
    }

    /// <summary>
    /// (Re)configures the LM Studio chat completions stub. Re-POSTing with the same
    /// mapping guid replaces the existing mapping, so the stub status can be changed
    /// per scenario.
    /// </summary>
    public async Task<WiremockConfigurationClient> ConfigureLlmChatCompletions(HttpStatusCode statusCode, string body)
    {
        var mapping = new MappingModelBuilder()
            .WithGuid(LlmMappingGuid)
            .WithRequest(request =>
            {
                request.WithPath(LlmChatCompletionsPath);
                request.WithMethods("POST");
            })
            .WithResponse(response =>
            {
                response.WithStatusCode((int)statusCode);
                response.WithBody(body);
            })
            .WithPriority(10) // Low priority base match
            .Build();

        await _wireMockAdminApi
            .PostMappingAsync(mapping);

        return this;
    }

    /// <summary>
    /// Configures the LM Studio chat completions stub for a given UserId / Partition.
    /// Can be re-configured to change behaviour
    /// </summary>
    public async Task<WiremockConfigurationClient> ConfigureLlmChatCompletionsForUser(HttpStatusCode statusCode, string userId, string body)
    {
        var mapping = new MappingModelBuilder()
            .WithGuid(LlmUserMappingGuid)
            .WithRequest(request =>
            {
                request.WithPath(LlmChatCompletionsPath);
                request.WithMethods("POST");
                request.WithHeader(LlmClient.PartitionTagHeader, userId);
            })
            .WithResponse(response =>
            {
                response.WithStatusCode((int)statusCode);
                response.WithBody(body);
            })
            .WithPriority(1) // Prioritise over base match.
            .Build();

        await _wireMockAdminApi
            .PostMappingAsync(mapping);

        return this;
    }

    /// <summary>
    /// Clears the recorded request log for the current session.
    /// </summary>
    public async Task ClearRequestsAsync()
    {
        await _wireMockAdminApi
            .ResetRequestsAsync();
    }

    /// <summary>
    /// Returns the request bodies recorded for the LLM chat completions endpoint, in order.
    /// Matches partition header to userId
    /// </summary>
    public async Task<List<string>> GetLlmRequestBodiesForUserAsync(string? userId)
    {
        var requests = await _wireMockAdminApi
            .GetRequestsAsync();

        var query = requests
            .Where(r => r.Request?.Path == LlmChatCompletionsPath);

        if (userId != null)
        {
            query = query.Where(r => r.Request?.Headers[LlmClient.PartitionTagHeader] == userId);
        }
        else
        {
            query = query.Where(r => r.Request?.Headers[LlmClient.PartitionTagHeader] == null);
        }

        return query
            .Select(r => r.Request.Body)
            .ToList();
    }
}
