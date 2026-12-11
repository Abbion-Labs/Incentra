using VariableCompensation.Domain.Enums;

namespace VariableCompensation.Application.Abstractions.Persistence;

public interface IAnalyticsRepository
{
    Task<int> GetActiveSubordinateCountAsync(long evaluatorEmployeeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DescriptiveRatingCountRow>> GetDescriptiveRatingCountsByEvaluatorAsync(
        long evaluatorEmployeeId,
        short year,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<decimal>> GetOverallAveragesByEvaluatorAsync(
        long evaluatorEmployeeId,
        short? year,
        CancellationToken cancellationToken);
}

/// <summary>
/// The evaluations of one year that got a descriptive rating, counted by status; drafts and statuses without any
/// evaluation are left out.
/// </summary>
public sealed record DescriptiveRatingCountRow(
    long DescriptiveRatingId,
    string Code,
    string Name,
    int SortOrder,
    IReadOnlyDictionary<EvaluationStatus, int> CountByStatus)
{
    /// <summary>
    /// The evaluations sent with this rating. One returned for revision is back with the evaluator, who may still
    /// change the rating, so it does not count until it is sent again.
    /// </summary>
    public int SentCount => this.CountByStatus
        .Where(x => x.Key != EvaluationStatus.Returned)
        .Sum(x => x.Value);
}
