using Microsoft.EntityFrameworkCore;
using VariableCompensation.Application.Abstractions.Persistence;
using VariableCompensation.Domain.Entities.Evaluation;

namespace VariableCompensation.Infrastructure.Persistence.Repositories;

public sealed class EvaluationSnapshotReader : IEvaluationSnapshotReader
{
    private readonly AppDbContext context;

    public EvaluationSnapshotReader(AppDbContext context) => this.context = context;

    public async Task<IReadOnlyList<SavedEvaluationSnapshot>> GetByEvaluationAsync(
        long evaluationId,
        CancellationToken cancellationToken)
    {
        var snapshots = await this.context.Set<EvaluationSnapshot>()
            .AsNoTracking()
            .Where(snapshot => snapshot.EvaluationId == evaluationId)
            .OrderBy(snapshot => snapshot.SavedAt)
            .ThenBy(snapshot => snapshot.Id)
            .ToListAsync(cancellationToken);

        var userIds = snapshots.Select(snapshot => snapshot.SavedByUserId).OfType<long>().Distinct().ToList();
        var names = await this.context.Employees
            .AsNoTracking()
            .Where(employee => employee.UserId != null && userIds.Contains(employee.UserId.Value))
            .ToDictionaryAsync(employee => employee.UserId!.Value, employee => employee.FullName, cancellationToken);

        return snapshots
            .Select(snapshot => new SavedEvaluationSnapshot(
                snapshot,
                snapshot.SavedByUserId is { } userId ? names.GetValueOrDefault(userId) : null))
            .ToList();
    }
}
