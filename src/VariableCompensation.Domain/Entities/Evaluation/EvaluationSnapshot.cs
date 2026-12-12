namespace VariableCompensation.Domain.Entities.Evaluation;

/// <summary>
/// What an evaluation looked like after one save. Snapshots are only added, never changed, and are read only to be
/// shown: averages, lists, analytics and the variable pay come from the evaluation itself. That is why an evaluation
/// has no way to reach its snapshots.
/// </summary>
public class EvaluationSnapshot
{
    public long Id { get; set; }

    public long EvaluationId { get; set; }

    /// <summary>The status the evaluation had when it was saved.</summary>
    public string Status { get; set; } = string.Empty;

    public DateTime SavedAt { get; set; }

    public long? SavedByUserId { get; set; }

    /// <summary>The goals, ratings, comments and averages as JSON, with the names in use at the time.</summary>
    public string Content { get; set; } = string.Empty;
}
