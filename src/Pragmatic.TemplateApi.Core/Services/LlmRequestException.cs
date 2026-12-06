namespace Pragmatic.TemplateApi.Core.Services;

public class LlmRequestException : Exception
{
    public LlmRequestException(string message)
        : base(message) { }

    public LlmRequestException(string message, Exception innerException)
        : base(message, innerException) { }
}
