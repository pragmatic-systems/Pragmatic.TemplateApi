using System.Net;
using System.Text.Json;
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

    private static readonly Guid LlmMappingGuid = new("9b2f6c1e-4d5a-4e6b-8c7d-1e2f3a4b5c6d");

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
            .Build();

        await _wireMockAdminApi
            .PostMappingAsync(mapping);

        return this;
    }

    /// <summary>
    /// Clears the recorded request log so each scenario starts with a clean capture.
    /// </summary>
    public async Task ResetLlmRequestLog()
    {
        await _wireMockAdminApi
            .ResetRequestsAsync();
    }

    /// <summary>
    /// Returns the request bodies recorded for the LLM chat completions endpoint, in order.
    /// </summary>
    public async Task<List<string>> GetLlmRequestBodiesAsync()
    {
        var requests = await _wireMockAdminApi
            .GetRequestsAsync();

        return requests
            .Where(r => r.Request?.Path == LlmChatCompletionsPath)
            .Select(r => r.Request.Body)
            .ToList();
    }
}
