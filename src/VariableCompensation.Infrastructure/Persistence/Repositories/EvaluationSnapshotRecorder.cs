using Microsoft.EntityFrameworkCore;
using VariableCompensation.Application.Evaluation.Models;
using VariableCompensation.Domain.Entities.Evaluation;

namespace VariableCompensation.Infrastructure.Persistence.Repositories;

/// <summary>
/// Keeps the history of evaluations. Every evaluation loaded for editing is copied as it was; when it is saved with
/// different content, a snapshot of the new content goes into the same transaction. Saving without a change, and a
/// change of status alone, add nothing.
/// </summary>
internal sealed class EvaluationSnapshotRecorder
{
    private readonly AppDbContext context;
    private readonly Dictionary<long, SavedState> saved = [];
    private readonly EvaluationContentNames names = new();

    public EvaluationSnapshotRecorder(AppDbContext context) => this.context = context;

    /// <summary>Remembers a tracked evaluation, just loaded with its details, as it is in the database.</summary>
    public void Watch(Evaluation evaluation)
    {
        // Loaded again in the same request it may already carry changes that are not saved yet.
        if (!this.saved.ContainsKey(evaluation.Id))
        {
            this.names.AddFrom(evaluation);
            this.saved[evaluation.Id] = SavedState.Of(evaluation, this.names);
        }
    }

    /// <summary>Adds a snapshot of every watched evaluation whose content changed. The caller saves.</summary>
    public async Task AddSnapshotsAsync(CancellationToken cancellationToken)
    {
        foreach (var (evaluationId, before) in this.saved.ToList())
        {
            if (!this.names.Cover(before.Evaluation))
            {
                await this.LoadNamesAsync(cancellationToken);
            }

            var now = SavedState.Of(before.Evaluation, this.names);
            if (now.Content == before.Content)
            {
                continue;
            }

            // An evaluation from before the history was kept: what it said until now is its first version. Nobody is
            // named as its author, because the last to touch it may be the controller who only returned it.
            if (before.Content != EvaluationContent.Of(new Evaluation(), this.names).ToJson()
                && !await this.context.Set<EvaluationSnapshot>()
                    .AnyAsync(snapshot => snapshot.EvaluationId == evaluationId, cancellationToken))
            {
                this.context.Add((before with { SavedByUserId = null }).ToSnapshot());
            }

            this.context.Add(now.ToSnapshot());
            this.saved[evaluationId] = now;
        }
    }

    private async Task LoadNamesAsync(CancellationToken cancellationToken) =>
        this.names.Add(
            await this.context.RatingLevels.AsNoTracking().ToListAsync(cancellationToken),
            await this.context.MeasureTypes.AsNoTracking().ToListAsync(cancellationToken),
            await this.context.DescriptiveRatings.AsNoTracking().ToListAsync(cancellationToken));

    private sealed record SavedState(
        Evaluation Evaluation,
        string Status,
        DateTime SavedAt,
        long? SavedByUserId,
        string Content)
    {
        public static SavedState Of(Evaluation evaluation, EvaluationContentNames names) =>
            new(
                evaluation,
                evaluation.Status.ToString(),
                evaluation.UpdatedAt,
                evaluation.UpdatedByUserId ?? evaluation.CreatedByUserId,
                EvaluationContent.Of(evaluation, names).ToJson());

        public EvaluationSnapshot ToSnapshot() =>
            new()
            {
                EvaluationId = this.Evaluation.Id,
                Status = this.Status,
                SavedAt = this.SavedAt,
                SavedByUserId = this.SavedByUserId,
                Content = this.Content,
            };
    }
}
