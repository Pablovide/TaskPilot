using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Tests.Common.Ids;

public class StronglyTypedIdTests
{
    public static TheoryData<string, Func<Guid, object>, Func<object>, Func<object, Guid>> Ids()
    {
        var data = new TheoryData<string, Func<Guid, object>, Func<object>, Func<object, Guid>>
        {
            { nameof(UserId), g => UserId.From(g), () => UserId.New(), o => ((UserId)o).Value },
            { nameof(TeamId), g => TeamId.From(g), () => TeamId.New(), o => ((TeamId)o).Value },
            { nameof(ProjectId), g => ProjectId.From(g), () => ProjectId.New(), o => ((ProjectId)o).Value },
            { nameof(TaskItemId), g => TaskItemId.From(g), () => TaskItemId.New(), o => ((TaskItemId)o).Value },
            { nameof(CommentId), g => CommentId.From(g), () => CommentId.New(), o => ((CommentId)o).Value },
            { nameof(AttachmentId), g => AttachmentId.From(g), () => AttachmentId.New(), o => ((AttachmentId)o).Value },
            { nameof(TaskLinkId), g => TaskLinkId.From(g), () => TaskLinkId.New(), o => ((TaskLinkId)o).Value },
            { nameof(ReassignmentId), g => ReassignmentId.From(g), () => ReassignmentId.New(), o => ((ReassignmentId)o).Value },
            { nameof(CheckpointId), g => CheckpointId.From(g), () => CheckpointId.New(), o => ((CheckpointId)o).Value },
            { nameof(TaskSummaryId), g => TaskSummaryId.From(g), () => TaskSummaryId.New(), o => ((TaskSummaryId)o).Value },
            { nameof(ActivityEntryId), g => ActivityEntryId.From(g), () => ActivityEntryId.New(), o => ((ActivityEntryId)o).Value },
            { nameof(RefinementRoundId), g => RefinementRoundId.From(g), () => RefinementRoundId.New(), o => ((RefinementRoundId)o).Value },
            { nameof(RefinementQuestionId), g => RefinementQuestionId.From(g), () => RefinementQuestionId.New(), o => ((RefinementQuestionId)o).Value },
            { nameof(AgentRunId), g => AgentRunId.From(g), () => AgentRunId.New(), o => ((AgentRunId)o).Value },
            { nameof(AgentDeliveryId), g => AgentDeliveryId.From(g), () => AgentDeliveryId.New(), o => ((AgentDeliveryId)o).Value },
            { nameof(StageExecutionId), g => StageExecutionId.From(g), () => StageExecutionId.New(), o => ((StageExecutionId)o).Value },
            { nameof(ChangeProposalId), g => ChangeProposalId.From(g), () => ChangeProposalId.New(), o => ((ChangeProposalId)o).Value },
            { nameof(RefreshTokenId), g => RefreshTokenId.From(g), () => RefreshTokenId.New(), o => ((RefreshTokenId)o).Value },
            { nameof(RepositoryLinkId), g => RepositoryLinkId.From(g), () => RepositoryLinkId.New(), o => ((RepositoryLinkId)o).Value },
        };

        return data;
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void FromRoundTripsGuid(string name, Func<Guid, object> from, Func<object> create, Func<object, Guid> value)
    {
        Assert.NotNull(name);
        Assert.NotNull(create);
        var guid = Guid.NewGuid();

        Assert.Equal(guid, value(from(guid)));
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void NewCreatesUniqueNonEmptyIds(string name, Func<Guid, object> from, Func<object> create, Func<object, Guid> value)
    {
        Assert.NotNull(name);
        Assert.NotNull(from);
        var first = create();
        var second = create();

        Assert.NotEqual(Guid.Empty, value(first));
        Assert.NotEqual(first, second);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void EqualityIsByGuidValue(string name, Func<Guid, object> from, Func<object> create, Func<object, Guid> value)
    {
        Assert.NotNull(name);
        Assert.NotNull(create);
        Assert.NotNull(value);
        var guid = Guid.NewGuid();

        Assert.Equal(from(guid), from(guid));
        Assert.Equal(from(guid).GetHashCode(), from(guid).GetHashCode());
        Assert.NotEqual(from(guid), from(Guid.NewGuid()));
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void ToStringReturnsGuidText(string name, Func<Guid, object> from, Func<object> create, Func<object, Guid> value)
    {
        Assert.NotNull(name);
        Assert.NotNull(create);
        Assert.NotNull(value);
        var guid = Guid.NewGuid();

        Assert.Equal(guid.ToString(), from(guid).ToString());
    }

    [Fact]
    public void DifferentIdTypesWithSameGuidAreNotEqual()
    {
        var guid = Guid.NewGuid();

        Assert.False(UserId.From(guid).Equals(TeamId.From(guid)));
    }

    [Fact]
    public void AiProviderConfigIdInstanceIsFixedAndNonEmpty()
    {
        Assert.Equal(AiProviderConfigId.Instance, AiProviderConfigId.Instance);
        Assert.NotEqual(Guid.Empty, AiProviderConfigId.Instance.Value);
        Assert.Equal(AiProviderConfigId.Instance, AiProviderConfigId.From(AiProviderConfigId.Instance.Value));
        Assert.Equal(AiProviderConfigId.Instance.Value.ToString(), AiProviderConfigId.Instance.ToString());
    }
}
