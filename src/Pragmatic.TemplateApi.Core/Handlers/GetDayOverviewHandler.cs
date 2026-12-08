using Pragmatic.CQRS;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Core.Services;

namespace Pragmatic.TemplateApi.Core.Handlers;

public class GetDayOverviewHandler : IRequestHandler<GetDayOverview, DayOverviewResult>
{
    private readonly IMediator _mediator;
    private readonly ILlmClient _llmClient;

    public GetDayOverviewHandler(IMediator mediator, ILlmClient llmClient)
    {
        _mediator = mediator;
        _llmClient = llmClient;
    }

    public async Task<DayOverviewResult> Handle(GetDayOverview request, CancellationToken cancellationToken)
    {
        var openItems = (await _mediator.Send(new SelectTodo(request.UserId), cancellationToken)).ToList();
        var sample = DayOverviewBuilder.SelectSample(openItems);

        var overview = await _llmClient.CompleteAsync(
            DayOverviewBuilder.SystemPrompt,
            DayOverviewBuilder.BuildUserPrompt(sample),
            cancellationToken);

        return new DayOverviewResult(overview, sample.IsBusy, sample.TotalOpen, sample.Items.Count, sample.Items);
    }
}

public record GetDayOverview(string UserId) : IRequest<DayOverviewResult>;
