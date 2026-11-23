using System.Reflection;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Domain.Tests.Tasks;

public class TaskErrorsTests
{
    private static List<DomainError> All() => typeof(TaskErrors)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(DomainError))
        .Select(f => (DomainError)f.GetValue(null)!)
        .ToList();

    [Fact]
    public void CatalogIsNotEmpty()
    {
        Assert.NotEmpty(All());
    }

    [Fact]
    public void CodesAreUnique()
    {
        var codes = All().Select(e => e.Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void CodesUseTasksPrefixAndHaveDescriptions()
    {
        foreach (var error in All())
        {
            Assert.StartsWith("Tasks.", error.Code, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(error.Description));
        }
    }

    [Fact]
    public void InvalidTransitionCodeIsStable()
    {
        Assert.Equal("Tasks.InvalidTransition", TaskErrors.InvalidTransition.Code);
    }

    [Theory]
    [InlineData("Tasks.TitleTooLong", ErrorType.Validation)]
    [InlineData("Tasks.CommentBodyTooLong", ErrorType.Validation)]
    [InlineData("Tasks.DescriptionTooLong", ErrorType.Validation)]
    [InlineData("Tasks.ManualPromotionRequiresHuman", ErrorType.Forbidden)]
    [InlineData("Tasks.ScoreRequired", ErrorType.Validation)]
    [InlineData("Tasks.ScoreNotAllowed", ErrorType.Validation)]
    [InlineData("Tasks.AssigneeNotAccessible", ErrorType.Validation)]
    [InlineData("Tasks.AttachmentNotFound", ErrorType.NotFound)]
    [InlineData("Tasks.AttachmentContentMissing", ErrorType.NotFound)]
    [InlineData("Tasks.LinkTargetInvalid", ErrorType.Validation)]
    public void NewErrorsHaveStableCodesAndKinds(string code, ErrorType type)
    {
        var error = Assert.Single(All(), e => e.Code == code);

        Assert.Equal(type, error.Type);
    }
}
