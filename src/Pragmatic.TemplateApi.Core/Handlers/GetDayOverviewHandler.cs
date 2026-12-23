using Microsoft.Extensions.Logging;
using Pragmatic.CQRS;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Core.Services;
using Pragmatic.TemplateApi.Database.Model;

namespace Pragmatic.TemplateApi.Core.Handlers;

public class GetDayOverviewHandler : IRequestHandler<GetDayOverview, DayOverviewResult>
{
    private readonly IMediator _mediator;
    private readonly IDayOverviewCacheStore _cacheStore;
    private readonly IDayOverviewJobEnqueuer _jobEnqueuer;
    private readonly ILogger<GetDayOverviewHandler> _logger;

    public GetDayOverviewHandler(
        IMediator mediator,
        IDayOverviewCacheStore cacheStore,
        IDayOverviewJobEnqueuer jobEnqueuer,
        ILogger<GetDayOverviewHandler> logger)
    {
        _mediator = mediator;
        _cacheStore = cacheStore;
        _jobEnqueuer = jobEnqueuer;
        _logger = logger;
    }

    public async Task<DayOverviewResult> Handle(GetDayOverview request, CancellationToken cancellationToken)
    {
        var openItems = (await _mediator.Send(new SelectTodo(request.UserId), cancellationToken)).ToList();
        var sample = DayOverviewBuilder.SelectSample(openItems);

        var dayKey = DateOnly.FromDateTime(DateTime.Today);
        var taskListHash = DayOverviewBuilder.ComputeTaskListHash(openItems.Select(r => r.ItemId));

        var row = await _cacheStore.FindAsync(request.UserId, dayKey, taskListHash, cancellationToken);

        switch (row?.Status)
        {
            case DayOverviewStatus.Ready:
                return Result(sample, row.Overview ?? string.Empty, DayOverviewStatus.Ready);

            case DayOverviewStatus.Pending:
                return Result(sample, string.Empty, DayOverviewStatus.Pending);

            case DayOverviewStatus.Failed:
                return Result(sample, string.Empty, DayOverviewStatus.Failed);
        }

        // No row, or a Superseded row left by an aborted job: claim first, then enqueue.
        // The claim is the de-dupe gate - the loser of the race never enqueues.
        if (await _cacheStore.TryClaimAsync(request.UserId, dayKey, taskListHash, cancellationToken))
        {
            _logger.LogInformation(
                "day-overview.claimed user={UserId} day={DayKey} hash={TaskListHash}",
                request.UserId, dayKey, taskListHash);

            await _jobEnqueuer.EnqueueAsync(request.UserId, dayKey, taskListHash, cancellationToken);
        }

        return Result(sample, string.Empty, DayOverviewStatus.Pending);
    }

    private static DayOverviewResult Result(DayOverviewBuilder.Sample sample, string overview, string status)
        => new(overview, sample.IsBusy, sample.TotalOpen, sample.Items.Count, sample.Items, status);
}

public record GetDayOverview(string UserId) : IRequest<DayOverviewResult>;
