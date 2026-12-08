using BenchmarkDotNet.Attributes;
using FluentValidation.Results;
using Pragmatic.TemplateApi.Core.Handlers;
using Pragmatic.TemplateApi.Core.Validators;

namespace Pragmatic.TemplateApi.Benchmark.Tests;

public class ValidatorBenchmark
{
    private readonly InsertTodoValidator subject = new InsertTodoValidator();
    private readonly InsertTodo validPayload;
    private readonly InsertTodo invalidPayload;

    public ValidatorBenchmark()
    {
        validPayload = new InsertTodo("user-1", "Title", "Description", DateTime.Today);
        invalidPayload = new InsertTodo("user-1", string.Empty, new string('a', 550), DateTime.Today.AddDays(-1));
    }

    [Benchmark]
    public ValidationResult ValidBenchmark() => subject.Validate(validPayload);

    [Benchmark]
    public ValidationResult InvalidBenchmark() => subject.Validate(invalidPayload);
}
