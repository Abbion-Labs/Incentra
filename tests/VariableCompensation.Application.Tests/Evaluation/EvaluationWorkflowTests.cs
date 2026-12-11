using FluentAssertions;
using EvaluationWorkflowService = VariableCompensation.Application.Evaluation.Services.EvaluationWorkflow;
using EvaluationWorkflowAction = VariableCompensation.Application.Evaluation.Services.EvaluationWorkflowAction;
using VariableCompensation.Domain;
using VariableCompensation.Domain.Entities.Evaluation;
using VariableCompensation.Domain.Enums;
using VariableCompensation.Testing.Common.Builders;

namespace VariableCompensation.Application.Tests.EvaluationWorkflowTests;

[Trait("Category", "Unit")]
public class EvaluationWorkflowTests
{
    [Theory]
    [InlineData(EvaluationStatus.Draft, "Submit", true, EvaluationStatus.Submitted)]
    [InlineData(EvaluationStatus.Submitted, "StartReview", true, EvaluationStatus.UnderReview)]
    [InlineData(EvaluationStatus.UnderReview, "Approve", true, EvaluationStatus.Approved)]
    [InlineData(EvaluationStatus.Submitted, "ReturnForRevision", true, EvaluationStatus.Returned)]
    [InlineData(EvaluationStatus.UnderReview, "ReturnForRevision", true, EvaluationStatus.Returned)]
    [InlineData(EvaluationStatus.Returned, "Submit", true, EvaluationStatus.Submitted)]
    [InlineData(EvaluationStatus.Approved, "Submit", false, EvaluationStatus.Approved)]
    [InlineData(EvaluationStatus.Draft, "Approve", false, EvaluationStatus.Draft)]
    [InlineData(EvaluationStatus.Returned, "Approve", false, EvaluationStatus.Returned)]
    [InlineData(EvaluationStatus.Returned, "ReturnForRevision", false, EvaluationStatus.Returned)]
    [InlineData(EvaluationStatus.Draft, "ReturnForRevision", false, EvaluationStatus.Draft)]
    public void TryGetNextStatus_ReturnsExpected(
        EvaluationStatus current,
        string actionName,
        bool expectedSuccess,
        EvaluationStatus expectedNextWhenSuccess)
    {
        var action = ParseAction(actionName);
        var success = EvaluationWorkflowService.TryGetNextStatus(current, action, out var next, out var error);

        success.Should().Be(expectedSuccess);
        if (expectedSuccess)
        {
            next.Should().Be(expectedNextWhenSuccess);
            error.Should().BeNull();
        }
        else
        {
            error.Should().Be(ErrorCodes.EvaluationActionNotAllowed);
        }
    }

    [Fact]
    public void ApplyTransition_Submit_SetsSubmittedAtAndIncrementsVersion()
    {
        var evaluation = new EvaluationBuilder().WithVersion(1).Build();
        var userId = 42L;

        EvaluationWorkflowService.ApplyTransition(
            evaluation, EvaluationStatus.Draft, EvaluationStatus.Submitted, userId, RoleCodes.Evaluator, null);

        evaluation.Status.Should().Be(EvaluationStatus.Submitted);
        evaluation.Version.Should().Be(2);
        evaluation.SubmittedAt.Should().NotBeNull();
        evaluation.StatusHistory.Should().ContainSingle(h =>
            h.FromStatus == nameof(EvaluationStatus.Draft) &&
            h.ToStatus == nameof(EvaluationStatus.Submitted) &&
            h.ChangedByUserId == userId &&
            h.ChangedByRoleCode == RoleCodes.Evaluator);
    }

    [Fact]
    public void ApplyTransition_ReturnForRevision_ResetsWorkflowDatesAndStoresComment()
    {
        var evaluation = new EvaluationBuilder()
            .WithStatus(EvaluationStatus.UnderReview)
            .Build();
        evaluation.SubmittedAt = DateTime.UtcNow.AddDays(-2);
        evaluation.ReviewedAt = DateTime.UtcNow.AddDays(-1);
        evaluation.ApprovedAt = DateTime.UtcNow;

        EvaluationWorkflowService.ApplyTransition(
            evaluation,
            EvaluationStatus.UnderReview,
            EvaluationStatus.Returned,
            7,
            RoleCodes.Controller,
            "Dopuniti merila");

        evaluation.Status.Should().Be(EvaluationStatus.Returned);
        evaluation.StatusHistory.Should().ContainSingle(h =>
            h.FromStatus == nameof(EvaluationStatus.UnderReview) &&
            h.ToStatus == nameof(EvaluationStatus.Returned) &&
            h.Comment == "Dopuniti merila");
        evaluation.SubmittedAt.Should().BeNull();
        evaluation.ReviewedAt.Should().BeNull();
        evaluation.ApprovedAt.Should().BeNull();
        evaluation.ControllerComment.Should().Be("Dopuniti merila");
        evaluation.RejectionReason.Should().Be("Dopuniti merila");
    }

    [Fact]
    public void ApplyTransition_SubmitAfterReturn_ClearsTheReturnCommentButKeepsTheReason()
    {
        var evaluation = new EvaluationBuilder().WithStatus(EvaluationStatus.Returned).Build();
        evaluation.ControllerComment = "Dopuniti merila";
        evaluation.RejectionReason = "Dopuniti merila";

        EvaluationWorkflowService.ApplyTransition(
            evaluation, EvaluationStatus.Returned, EvaluationStatus.Submitted, 42, RoleCodes.Evaluator, null);

        evaluation.Status.Should().Be(EvaluationStatus.Submitted);
        evaluation.SubmittedAt.Should().NotBeNull();
        evaluation.ControllerComment.Should().BeNull();
        evaluation.RejectionReason.Should().Be("Dopuniti merila");
    }

    [Fact]
    public void CanEdit_OnlyWhileTheEvaluatorHasIt()
    {
        EvaluationWorkflowService.CanEdit(EvaluationStatus.Draft).Should().BeTrue();
        EvaluationWorkflowService.CanEdit(EvaluationStatus.Returned).Should().BeTrue();
        EvaluationWorkflowService.CanEdit(EvaluationStatus.Submitted).Should().BeFalse();
        EvaluationWorkflowService.CanEdit(EvaluationStatus.UnderReview).Should().BeFalse();
        EvaluationWorkflowService.CanEdit(EvaluationStatus.Approved).Should().BeFalse();
    }

    private static EvaluationWorkflowAction ParseAction(string actionName) =>
        actionName switch
        {
            "Submit" => EvaluationWorkflowAction.Submit,
            "StartReview" => EvaluationWorkflowAction.StartReview,
            "Approve" => EvaluationWorkflowAction.Approve,
            "ReturnForRevision" => EvaluationWorkflowAction.ReturnForRevision,
            _ => throw new ArgumentOutOfRangeException(nameof(actionName)),
        };
}
