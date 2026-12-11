namespace VariableCompensation.Application.Abstractions.Notifications;

public interface IEvaluationNotificationService
{
    Task NotifySubmittedForReviewAsync(long evaluationId, CancellationToken cancellationToken);

    Task NotifyApprovedAsync(long evaluationId, CancellationToken cancellationToken);

    Task NotifyReturnedForRevisionAsync(long evaluationId, string revisionComment, CancellationToken cancellationToken);

    /// <summary>
    /// Evaluations returned together with one comment: each evaluator gets a single email listing theirs.
    /// </summary>
    Task NotifyManyReturnedForRevisionAsync(
        IReadOnlyCollection<long> evaluationIds,
        string revisionComment,
        CancellationToken cancellationToken);
}
