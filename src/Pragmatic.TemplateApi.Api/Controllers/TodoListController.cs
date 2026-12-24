using System;
using System.Threading;
using System.Threading.Tasks;
using Amazon.S3;
using Amazon.S3.Model;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Pragmatic.CQRS;
using Pragmatic.TemplateApi.Core.Handlers;
using Pragmatic.TemplateApi.Core.Model;
using Pragmatic.TemplateApi.Database.Model;
using Pragmatic.TemplateApi.Instrumentation;

namespace Pragmatic.TemplateApi.Api.Controllers;

[ApiController]
[Route("todo-list")]
public class TodoListController
    : ControllerBase
{
    private readonly IBackgroundJobClient _backgroundJobClient;
    private readonly IMediator _mediator;
    private readonly AmazonS3Client _s3;
    private readonly StorageOptions _storage;

    public TodoListController(IBackgroundJobClient backgroundJobClient, IMediator mediator, AmazonS3Client s3, IOptions<StorageOptions> storage)
    {
        _backgroundJobClient = backgroundJobClient;
        _mediator = mediator;
        _s3 = s3;
        _storage = storage.Value;
    }

    [HttpGet("v1")]
    [Authorize(Policy = Roles.TodoListRead)]
    [EnableRateLimiting("Basic")]
    public async Task<IActionResult> GetItems(CancellationToken ct)
    {
        var result = await _mediator.Send(new SelectTodo(User.GetUserId()), ct);
        return Ok(result);
    }

    [HttpGet("v1/day-overview")]
    [Authorize(Policy = Roles.TodoListRead)]
    [EnableRateLimiting("Basic")]
    public async Task<IActionResult> GetDayOverview(CancellationToken ct)
    {
        var result = await _mediator.Send(new GetDayOverview(User.GetUserId()), ct);

        return result.Status switch
        {
            DayOverviewStatus.Ready => Ok(result),
            DayOverviewStatus.Pending => Accepted(result),
            DayOverviewStatus.Failed => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { error = "The LLM service is unavailable, so the day overview could not be generated. Please try again later." }),
            _ => StatusCode(
                StatusCodes.Status500InternalServerError,
                new { error = "The day overview is in an unexpected state." }),
        };
    }

    [HttpPost("v1")]
    [Authorize(Policy = Roles.TodoListWrite)]
    [EnableRateLimiting("Basic")]
    public async Task<IActionResult> InsertItem(InsertTodoDto insert, CancellationToken ct)
    {
        var request = new InsertTodo(User.GetUserId(), insert.Title, insert.Description, insert.DueDate);
        var result = await _mediator.Send(request, ct);
        return Ok(result);
    }

    [HttpPost("v1/upload")]
    [Authorize(Policy = Roles.TodoListWrite)]
    [EnableRateLimiting("Basic")]
    public async Task<IActionResult> UploadCsv(IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest("No file uploaded.");
        }

        if (!file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("Only CSV files are supported.");
        }

        var objectKey = $"csv-imports/{Guid.NewGuid()}-{file.FileName}";

        using var stream = file.OpenReadStream();
        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _storage.Bucket,
            Key = objectKey,
            InputStream = stream,
        });

        // Queue the background job to process the CSV, importing as the authenticated user.
        _backgroundJobClient.Enqueue<CsvImportJobHandler>(
            handler => handler.ImportCsv(objectKey, User.GetUserId()));

        var response = new CsvUploadResult(objectKey, "CSV uploaded and queued for import.");
        return Ok(response);
    }
}
