namespace VariableCompensation.Application.Evaluation.Models;

/// <summary>When an evaluation was created and every version saved since, for reading only.</summary>
public sealed class EvaluationHistoryResponse
{
    public DateTime CreatedAt { get; init; }

    /// <summary>Newest first. Empty while nothing has changed since the history is kept.</summary>
    public IReadOnlyList<EvaluationSnapshotResponse> Versions { get; init; } = [];
}

/// <summary>One version of an evaluation, for reading only.</summary>
public sealed class EvaluationSnapshotResponse
{
    public long Id { get; init; }

    /// <summary>The place of the version in the history, from 1.</summary>
    public int Number { get; init; }

    public DateTime SavedAt { get; init; }

    public string? SavedByName { get; init; }

    /// <summary>The status the evaluation had when this version was saved.</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>What happened to the evaluation while it said this: sent, returned, approved. Oldest first.</summary>
    public IReadOnlyList<EvaluationStatusHistoryResponse> StatusChanges { get; init; } = [];

    public EvaluationContent Content { get; init; } = new();
}
