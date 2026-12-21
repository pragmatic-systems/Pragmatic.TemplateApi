namespace Pragmatic.TemplateApi.Core.Model;

public record TodoSummary(string Title, string Description, DateTimeOffset DueDate);

public record DayOverviewResult(
    string Overview,
    bool IsBusy,
    int TotalOpen,
    int ItemsIncluded,
    IReadOnlyList<TodoSummary> Items,
    string Status);
