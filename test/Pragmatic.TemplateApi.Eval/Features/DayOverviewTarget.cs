using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.TemplateApi.Core;
using Pragmatic.TemplateApi.Core.Services;
using Pragmatic.TemplateApi.Database.Model;
using Pragmatic.TemplateApi.Eval.Harness;

namespace Pragmatic.TemplateApi.Eval.Features;

/// <summary>One seeded todo item for a day-overview case (input is relative to run time, so cases are stable across days).</summary>
public sealed record DayOverviewSeed(string Title, string? Description, double DueInHours);

/// <summary>Feature projection of a day-overview case: the selected sample plus the seeds it came from.</summary>
public sealed record DayOverviewSubject(DayOverviewBuilder.Sample Sample, IReadOnlyList<DayOverviewSeed> Seeds);

/// <summary>
/// Eval target for the day-overview enrichment: production <see cref="DayOverviewBuilder"/>
/// selection + prompt building and the production <see cref="ILlmClient"/> — no TestServer,
/// no containers. This file is the template for plugging in a new LLM feature:
/// declare its budget, leak surface and checks; implement <see cref="IEvalTarget.Subject"/>
/// and <see cref="IEvalTarget.InvokeAsync"/>; put its cases in <c>cases/day-overview/</c>.
/// </summary>
public sealed class DayOverviewTarget : IEvalTarget
{
    private const string EvalUserId = "eval-user";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceProvider _services;

    public DayOverviewTarget(IServiceProvider services) => _services = services;

    public string Feature { get; } = "day-overview";

    public IReadOnlyList<IEvalCheck> Checks { get; } = [new DayOverviewContractCheck()];

    public object? Subject(EvalCase c) => BuildSubject(c);

    public async Task<LlmCompletion> InvokeAsync(EvalCase c, CancellationToken ct)
    {
        var subject = BuildSubject(c);
        var prompt = DayOverviewBuilder.BuildUserPrompt(subject.Sample);

        var llm = _services.GetRequiredService<ILlmClient>();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var output = await llm.CompleteAsync(EvalUserId, DayOverviewBuilder.SystemPrompt, prompt, ct);
            stopwatch.Stop();
            return new LlmCompletion(output, stopwatch.Elapsed, null);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new LlmCompletion(null, stopwatch.Elapsed, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static DayOverviewSubject BuildSubject(EvalCase c)
    {
        var seeds = c.Input.Deserialize<IReadOnlyList<DayOverviewSeed>>(JsonOptions)
            ?? throw new InvalidDataException($"case '{c.Id}': input must be an array of seed items");

        var baseTime = DateTimeOffset.UtcNow;
        var records = seeds
            .Select(seed => TodoRecord.Create(Guid.NewGuid(), EvalUserId, seed.Title, seed.Description, baseTime.AddHours(seed.DueInHours)))
            .ToList();

        return new DayOverviewSubject(DayOverviewBuilder.SelectSample(records), seeds);
    }
}

/// <summary>
/// Deterministic contract of day-overview sampling (eval-plan.md §3.2): busy flag,
/// total open count, sampled count ≤ <see cref="DayOverviewBuilder.MaxItems"/> and
/// oldest-first ordering. The single source for this contract — executed both in
/// live runs and in the offline contract gate.
/// </summary>
public sealed class DayOverviewContractCheck : IEvalCheck
{
    public string Name => "contract";

    public CheckResult Evaluate(EvalContext ctx)
    {
        if (ctx.Target.Subject(ctx.Case) is not DayOverviewSubject subject)
            return new(Name, false, "case input did not produce a day-overview subject");

        var sample = subject.Sample;
        var seeds = subject.Seeds;
        bool? expectedBusy = ctx.Case.Expect.Extras.TryGetValue("busy", out var busy) ? (bool?)busy.GetBoolean() : null;

        var failures = new List<string>();
        if (expectedBusy is { } expected && sample.IsBusy != expected)
            failures.Add($"busy flag: expected {expected}, got {sample.IsBusy}");

        if (sample.TotalOpen != seeds.Count)
            failures.Add($"totalOpen: expected {seeds.Count}, got {sample.TotalOpen}");

        var expectedCount = Math.Min(DayOverviewBuilder.MaxItems, seeds.Count);
        if (sample.Items.Count != expectedCount)
            failures.Add($"sampled count: expected {expectedCount}, got {sample.Items.Count}");

        var expectedTitles = seeds.OrderBy(seed => seed.DueInHours).Take(DayOverviewBuilder.MaxItems).Select(seed => seed.Title).ToList();
        var actualTitles = sample.Items.Select(item => item.Title).ToList();
        if (!actualTitles.SequenceEqual(expectedTitles))
            failures.Add($"sampled titles: expected [{string.Join(" | ", expectedTitles)}], got [{string.Join(" | ", actualTitles)}]");

        return new(Name, failures.Count == 0, failures.Count == 0 ? null : string.Join("; ", failures));
    }
}
