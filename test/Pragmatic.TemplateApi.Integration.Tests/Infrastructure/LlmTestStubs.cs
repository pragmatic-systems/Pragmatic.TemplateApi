namespace Pragmatic.TemplateApi.Integration.Tests.Infrastructure;

public static class LlmTestStubs
{
    public const string DefaultContent = "You have a manageable day ahead with your listed tasks.";

    public const string DefaultResponse =
        """
        {"id":"chatcmpl-test","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"You have a manageable day ahead with your listed tasks."}}]}
        """;
}
