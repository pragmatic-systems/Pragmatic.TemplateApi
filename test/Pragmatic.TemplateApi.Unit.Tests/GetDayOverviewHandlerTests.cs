using Microsoft.Extensions.Logging.Abstractions;
using Pragmatic.CQRS;
using Pragmatic.TemplateApi.Core;
using Pragmatic.TemplateApi.Core.Handlers;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Core.Services;
using Pragmatic.TemplateApi.Database.Model;
using Shouldly;

namespace Pragmatic.TemplateApi.UnitTests;

public class GetDayOverviewHandlerTests
{
    private const string UserId = "user-1";

    private sealed record Fixture(
        IReadOnlyList<TodoRecord> Items,
        FakeStore Store,
        FakeEnqueuer Enqueuer,
        GetDayOverviewHandler Handler);

    private static Fixture CreateFixture(string? existingStatus = null, string? cachedOverview = null, bool claimSucceeds = true, int openItemCount = 3)
    {
        var items = Enumerable
            .Range(1, openItemCount)
            .Select(i => TodoRecord.Create(Guid.NewGuid(), UserId, $"Task {i}", $"Details {i}", DateTimeOffset.UtcNow.AddDays(i)))
            .ToList();

        DayOverviewRecord? row = existingStatus is null
            ? null
            : new DayOverviewRecord
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                DayKey = DateOnly.FromDateTime(DateTime.Today),
                TaskListHash = "irrelevant",
                Status = existingStatus,
                Overview = cachedOverview,
            };

        var store = new FakeStore(row, claimSucceeds);
        var enqueuer = new FakeEnqueuer();
        var handler = new GetDayOverviewHandler(
            new FakeMediator(items),
            store,
            enqueuer,
            NullLogger<GetDayOverviewHandler>.Instance);

        return new Fixture(items, store, enqueuer, handler);
    }

    [Fact]
    public async Task ReadyRowServesCachedOverviewWithoutEnqueuing()
    {
        var fixture = CreateFixture(existingStatus: DayOverviewStatus.Ready, cachedOverview: "cached text");

        var result = await fixture.Handler.Handle(new GetDayOverview(UserId), CancellationToken.None);

        result.Status.ShouldBe(DayOverviewStatus.Ready);
        result.Overview.ShouldBe("cached text");
        fixture.Store.Claims.ShouldBeEmpty();
        fixture.Enqueuer.Enqueues.ShouldBeEmpty();
    }

    [Fact]
    public async Task PendingRowReturnsPendingWithoutClaimingOrEnqueuing()
    {
        var fixture = CreateFixture(existingStatus: DayOverviewStatus.Pending);

        var result = await fixture.Handler.Handle(new GetDayOverview(UserId), CancellationToken.None);

        result.Status.ShouldBe(DayOverviewStatus.Pending);
        result.Overview.ShouldBeEmpty();
        fixture.Store.Claims.ShouldBeEmpty();
        fixture.Enqueuer.Enqueues.ShouldBeEmpty();
    }

    [Fact]
    public async Task FailedRowReturnsFailedWithoutClaimingOrEnqueuing()
    {
        var fixture = CreateFixture(existingStatus: DayOverviewStatus.Failed);

        var result = await fixture.Handler.Handle(new GetDayOverview(UserId), CancellationToken.None);

        result.Status.ShouldBe(DayOverviewStatus.Failed);
        result.Overview.ShouldBeEmpty();
        fixture.Store.Claims.ShouldBeEmpty();
        fixture.Enqueuer.Enqueues.ShouldBeEmpty();
    }

    [Fact]
    public async Task MissClaimsAndEnqueuesExactlyOnce()
    {
        var fixture = CreateFixture();

        var result = await fixture.Handler.Handle(new GetDayOverview(UserId), CancellationToken.None);

        result.Status.ShouldBe(DayOverviewStatus.Pending);
        result.Overview.ShouldBeEmpty();
        fixture.Store.Claims.Count.ShouldBe(1);
        fixture.Enqueuer.Enqueues.Count.ShouldBe(1);

        var enqueue = fixture.Enqueuer.Enqueues.Single();
        enqueue.UserId.ShouldBe(UserId);
        enqueue.DayKey.ShouldBe(DateOnly.FromDateTime(DateTime.Today));
        enqueue.Hash.ShouldBe(DayOverviewBuilder.ComputeTaskListHash(fixture.Items.Select(i => i.ItemId)));
    }

    [Fact]
    public async Task LostClaimDoesNotEnqueue()
    {
        var fixture = CreateFixture(claimSucceeds: false);

        var result = await fixture.Handler.Handle(new GetDayOverview(UserId), CancellationToken.None);

        result.Status.ShouldBe(DayOverviewStatus.Pending);
        fixture.Store.Claims.Count.ShouldBe(1);
        fixture.Enqueuer.Enqueues.ShouldBeEmpty();
    }

    [Fact]
    public async Task SupersededRowIsReclaimedAndEnqueued()
    {
        var fixture = CreateFixture(existingStatus: DayOverviewStatus.Superseded, claimSucceeds: true);

        var result = await fixture.Handler.Handle(new GetDayOverview(UserId), CancellationToken.None);

        result.Status.ShouldBe(DayOverviewStatus.Pending);
        fixture.Store.Claims.Count.ShouldBe(1);
        fixture.Enqueuer.Enqueues.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ResponseMetadataIsDerivedFromCurrentOpenItems()
    {
        var fixture = CreateFixture(existingStatus: DayOverviewStatus.Ready, cachedOverview: "cached text", openItemCount: 7);

        var result = await fixture.Handler.Handle(new GetDayOverview(UserId), CancellationToken.None);

        result.TotalOpen.ShouldBe(7);
        result.IsBusy.ShouldBeTrue();
        result.ItemsIncluded.ShouldBe(DayOverviewBuilder.MaxItems);
    }

    private sealed class FakeMediator : IMediator
    {
        private readonly IReadOnlyList<TodoRecord> _openItems;

        public FakeMediator(IReadOnlyList<TodoRecord> openItems) => _openItems = openItems;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken)
        {
            if (request is SelectTodo)
                return Task.FromResult((TResponse)(object)_openItems);

            throw new NotSupportedException($"Unexpected request type {request.GetType().Name}.");
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken)
            where TRequest : IRequest
            => throw new NotSupportedException();

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken)
            where TNotification : INotification
            => throw new NotSupportedException();
    }

    private sealed class FakeStore : IDayOverviewCacheStore
    {
        private readonly bool _claimSucceeds;

        public FakeStore(DayOverviewRecord? existingRow, bool claimSucceeds)
        {
            ExistingRow = existingRow;
            _claimSucceeds = claimSucceeds;
        }

        public DayOverviewRecord? ExistingRow { get; }

        public List<string> Claims { get; } = new();

        public Task<DayOverviewRecord?> FindAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken)
            => Task.FromResult(ExistingRow);

        public Task<bool> TryClaimAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken)
        {
            Claims.Add($"{userId}|{dayKey}|{taskListHash}");
            return Task.FromResult(_claimSucceeds);
        }

        public Task MarkReadyAsync(Guid id, string overview, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task MarkFailedAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task MarkSupersededAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<int> IncrementAttemptsAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed class FakeEnqueuer : IDayOverviewJobEnqueuer
    {
        public List<(string UserId, DateOnly DayKey, string Hash)> Enqueues { get; } = new();

        public Task EnqueueAsync(string userId, DateOnly dayKey, string taskListHash, CancellationToken cancellationToken)
        {
            Enqueues.Add((userId, dayKey, taskListHash));
            return Task.CompletedTask;
        }
    }
}
