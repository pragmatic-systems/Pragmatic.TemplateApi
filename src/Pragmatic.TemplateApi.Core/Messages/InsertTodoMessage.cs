namespace Pragmatic.TemplateApi.Core.Messages;

public record InsertTodoMessage(string? Title, string? Description, DateTime DueDate, string? UserId)
{
}
