using Pragmatic.TemplateApi.Core.Handlers;
using Pragmatic.TemplateApi.Core.Validators;
using Shouldly;

namespace Pragmatic.TemplateApi.UnitTests;

public class InsertTodoValidatorTests
{
    private readonly InsertTodoValidator _validator = new InsertTodoValidator();

    [Fact]
    public void CanPassValidRecord()
    {
        var args = new InsertTodo("user-1", "Title", "Desc", DateTime.UtcNow.Date);
        var result = _validator.Validate(args);
        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void UserIdCannotBeEmpty(string? value)
    {
        // value is intentionally null/empty here; the validator under test is what guards the non-null contract.
        var args = new InsertTodo(value!, "Title", "Desc", DateTime.UtcNow.Date.AddDays(1));
        var result = _validator.Validate(args);
        result.IsValid.ShouldBeFalse();

        var error = result.Errors.Single(e => e.PropertyName == "UserId");
        error.ErrorCode.ShouldBe("NotEmptyValidator");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void TitleCannotBeEmpty(string? value)
    {
        var args = new InsertTodo("user-1", value, "Desc", DateTime.UtcNow.Date.AddDays(1));
        var result = _validator.Validate(args);
        result.IsValid.ShouldBeFalse();

        var error = result.Errors.Single();
        error.PropertyName.ShouldBe("Title");
        error.ErrorCode.ShouldBe("NotEmptyValidator");
    }

    [Fact]
    public void TitleCannotBeOver128()
    {
        var longString = new string('a', 129);
        var args = new InsertTodo("user-1", longString, "Desc", DateTime.UtcNow.Date.AddDays(1));
        var result = _validator.Validate(args);
        result.IsValid.ShouldBeFalse();

        var error = result.Errors.Single();
        error.PropertyName.ShouldBe("Title");
        error.ErrorCode.ShouldBe("MaximumLengthValidator");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void DescriptionCannotBeEmpty(string? value)
    {
        var args = new InsertTodo("user-1", "Title", value, DateTime.UtcNow.Date.AddDays(1));
        var result = _validator.Validate(args);
        result.IsValid.ShouldBeFalse();

        var error = result.Errors.Single();
        error.PropertyName.ShouldBe("Description");
        error.ErrorCode.ShouldBe("NotEmptyValidator");
    }

    [Fact]
    public void DescriptionCannotBeOver512()
    {
        var longString = new string('a', 513);
        var args = new InsertTodo("user-1", "Title", longString, DateTime.UtcNow.Date.AddDays(1));
        var result = _validator.Validate(args);
        result.IsValid.ShouldBeFalse();

        var error = result.Errors.Single();
        error.PropertyName.ShouldBe("Description");
        error.ErrorCode.ShouldBe("MaximumLengthValidator");
    }

    [Fact]
    public void DueDateCannotBeInPast()
    {
        var args = new InsertTodo("user-1", "Title", "Desc", DateTime.UtcNow.Date.AddDays(-1));
        var result = _validator.Validate(args);
        result.IsValid.ShouldBeFalse();

        var error = result.Errors.Single();
        error.PropertyName.ShouldBe("DueDate");
        error.ErrorMessage.ShouldBe("DueDate cannot be in the past.");
    }
}
