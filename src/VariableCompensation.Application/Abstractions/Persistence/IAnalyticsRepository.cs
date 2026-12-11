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
/// The evaluations of one year that got a descriptive rating, counted by status; statuses without any evaluation
/// are left out.
/// </summary>
public sealed record DescriptiveRatingCountRow(
    long DescriptiveRatingId,
    string Code,
    string Name,
    int SortOrder,
    IReadOnlyDictionary<EvaluationStatus, int> CountByStatus)
{
    public int Count => this.CountByStatus.Values.Sum();
}
