using VariableCompensation.Domain.Entities.Evaluation;

namespace VariableCompensation.Application.Abstractions.Persistence;

/// <summary>
/// Earlier versions of an evaluation, for showing them and nothing else: the architecture tests allow only the query
/// behind the history view to use this.
/// </summary>
public interface IEvaluationSnapshotReader
{
    /// <summary>The snapshots of the evaluation, oldest first.</summary>
    Task<IReadOnlyList<SavedEvaluationSnapshot>> GetByEvaluationAsync(
        long evaluationId,
        CancellationToken cancellationToken);
}

/// <param name="SavedByName">The employee behind the account that saved, if it has one.</param>
public sealed record SavedEvaluationSnapshot(EvaluationSnapshot Snapshot, string? SavedByName);
