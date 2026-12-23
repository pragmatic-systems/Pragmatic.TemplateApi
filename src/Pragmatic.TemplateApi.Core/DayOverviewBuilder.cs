using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Core;

/// <summary>
/// Pure selection and prompt-building logic for the day overview,
/// kept separate from the handler so it can be unit tested without a database or LLM service.
/// </summary>
public static class DayOverviewBuilder
{
    public const int MaxItems = 5;

    public sealed record Sample(IReadOnlyList<TodoSummary> Items, bool IsBusy, int TotalOpen);

    /// <summary>
    /// TodoRecord has no created-at column, so "oldest" is approximated by the earliest due date.
    /// </summary>
    public static Sample SelectSample(IEnumerable<TodoRecord> open)
    {
        var ordered = open
            .OrderBy(r => r.DueDate)
            .ThenBy(r => r.ItemId)
            .ToList();

        var isBusy = ordered.Count > MaxItems;

        var items = ordered
            .Take(MaxItems)
            .Select(r => new TodoSummary(r.Title, r.Description, r.DueDate))
            .ToList();

        return new Sample(items, isBusy, ordered.Count);
    }

    /// <summary>
    /// Canonical hash of the user's open task set, used as the cache key component.
    /// Sorted + separator-joined so the hash is deterministic, order-independent and
    /// set-sensitive. Covers ids only: title/due-date edits do not invalidate the cache.
    /// </summary>
    public static string ComputeTaskListHash(IEnumerable<Guid> openItemIds)
    {
        var canonical = string.Join(";", openItemIds.Distinct().OrderBy(id => id));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    public static string SystemPrompt { get; } =
        "You are a concise assistant. Summarize the user's todo list into a short, friendly overview of their day, in 2 to 4 sentences.";

    public static string BuildUserPrompt(Sample sample)
    {
        var instruction = sample.IsBusy
            ? "The user has more open tasks than are listed below. Write the overview and clearly tell them they have a busy day."
            : "Write the overview based on the open tasks listed below.";

        var payload = new
        {
            instruction,
            openTaskCount = sample.TotalOpen,
            isBusy = sample.IsBusy,
            items = sample.Items,
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}
