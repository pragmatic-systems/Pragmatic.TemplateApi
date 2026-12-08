using Pragmatic.CQRS;
using Pragmatic.TemplateApi.Database;
using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Core.Handlers;

public class InsertTodoItemHandler : IRequestHandler<InsertTodo, TodoRecord>
{
    private readonly ApplicationDbContext _dbContext;

    public InsertTodoItemHandler(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TodoRecord> Handle(InsertTodo request, CancellationToken cancellationToken)
    {
        var record = TodoRecord.Create(
            Guid.NewGuid(),
            request.UserId,
            request.Title,
            request.Description,
            request.DueDate.ToUniversalTime());

        _dbContext.TodoRecords.Add(record);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return record;
    }
}

/// <summary>
/// Internal request object. The <c>UserId</c> is supplied by the calling boundary
/// (Api, Consumer or Worker) and must never be bound from client wire data.
/// </summary>
public record InsertTodo(string UserId, string? Title, string? Description, DateTime DueDate)
    : IRequest<TodoRecord>;
