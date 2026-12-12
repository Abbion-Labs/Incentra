using MediatR;
using VariableCompensation.Application.Abstractions.Persistence;
using VariableCompensation.Application.Evaluation.Models;
using VariableCompensation.Application.Evaluation.Services;

namespace VariableCompensation.Application.Evaluation.Queries;

/// <summary>
/// When an evaluation was created and every version of it, newest first. Null when there is no such evaluation, or the
/// user may not read its history.
/// </summary>
public sealed record GetEvaluationSnapshotsQuery(long EvaluationId) : IRequest<EvaluationHistoryResponse?>;

public sealed class GetEvaluationSnapshotsQueryHandler
    : IRequestHandler<GetEvaluationSnapshotsQuery, EvaluationHistoryResponse?>
{
    private readonly IEvaluationRepository evaluationRepository;
    private readonly IEvaluationSnapshotReader snapshotReader;
    private readonly EvaluationAccessService accessService;

    public GetEvaluationSnapshotsQueryHandler(
        IEvaluationRepository evaluationRepository,
        IEvaluationSnapshotReader snapshotReader,
        EvaluationAccessService accessService)
    {
        this.evaluationRepository = evaluationRepository;
        this.snapshotReader = snapshotReader;
        this.accessService = accessService;
    }

    public async Task<EvaluationHistoryResponse?> Handle(
        GetEvaluationSnapshotsQuery request,
        CancellationToken cancellationToken)
    {
        var evaluation = await this.evaluationRepository.FindByIdAsync(request.EvaluationId, cancellationToken);
        if (evaluation is null ||
            (await this.accessService.EnsureCanViewHistoryAsync(evaluation, cancellationToken)).IsFailure)
        {
            return null;
        }

        var saved = await this.snapshotReader.GetByEvaluationAsync(request.EvaluationId, cancellationToken);
        var statusChanges = (await this.evaluationRepository.GetStatusHistoryAsync(request.EvaluationId, cancellationToken))
            .OrderBy(change => change.ChangedAt)
            .ThenBy(change => change.Id)
            .ToList();

        var versions = saved
            .Select((version, index) =>
            {
                var until = index + 1 < saved.Count ? saved[index + 1].Snapshot.SavedAt : DateTime.MaxValue;
                return new EvaluationSnapshotResponse
                {
                    Id = version.Snapshot.Id,
                    Number = index + 1,
                    SavedAt = version.Snapshot.SavedAt,
                    SavedByName = version.SavedByName,
                    Status = version.Snapshot.Status,
                    StatusChanges = statusChanges
                        .Where(change => change.ChangedAt >= version.Snapshot.SavedAt && change.ChangedAt < until)
                        .Select(EvaluationMappings.ToStatusHistory)
                        .ToList(),
                    Content = EvaluationContent.FromJson(version.Snapshot.Content),
                };
            })
            .Reverse()
            .ToList();
        return new EvaluationHistoryResponse { CreatedAt = evaluation.CreatedAt, Versions = versions };
    }
}
