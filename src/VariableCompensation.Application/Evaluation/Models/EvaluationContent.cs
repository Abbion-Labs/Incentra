using System.Text.Json;
using VariableCompensation.Domain.Entities.Lookup;
using EvaluationEntity = VariableCompensation.Domain.Entities.Evaluation.Evaluation;

namespace VariableCompensation.Application.Evaluation.Models;

/// <summary>
/// Everything an evaluator enters in an evaluation, and the averages that follow from it, as kept in its history.
/// Names and labels are copied, so renaming a rating or a measure later does not change what an old version says.
/// The status and the controller's comments are not here: the status history has them.
/// </summary>
public sealed record EvaluationContent
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public DateTime? ConversationAt { get; init; }

    public string? EvaluatorComment { get; init; }

    public bool ConditionsFulfilled { get; init; } = true;

    public string? ConditionsNotMetComment { get; init; }

    public IReadOnlyList<EvaluationContentGoal> Goals { get; init; } = [];

    public IReadOnlyList<string> Conditions { get; init; } = [];

    public IReadOnlyList<string> Criteria { get; init; } = [];

    public IReadOnlyList<EvaluationContentMeasure> Measures { get; init; } = [];

    public EvaluationContentTraining Training { get; init; } = new();

    public decimal? GoalsAverage { get; init; }

    public decimal? MeasuresAverage { get; init; }

    public decimal? OverallAverage { get; init; }

    public string? DescriptiveRatingName { get; init; }

    /// <summary>
    /// Copies the evaluation as it is now. The same content always gives an equal copy, whether it has just been
    /// entered or was read from the database.
    /// </summary>
    public static EvaluationContent Of(EvaluationEntity evaluation, EvaluationContentNames names) =>
        new()
        {
            ConversationAt = Stored(evaluation.ConversationAt),
            EvaluatorComment = Text(evaluation.EvaluatorComment),
            ConditionsFulfilled = evaluation.ConditionsFulfilled,
            ConditionsNotMetComment = Text(evaluation.ConditionsNotMetComment),
            Goals = evaluation.Goals
                .OrderBy(goal => goal.SortOrder)
                .Select(goal => new EvaluationContentGoal(
                    goal.Description,
                    Number(goal.Weight),
                    names.RatingOf(goal.RatingLevelId),
                    Text(goal.Comment)))
                .ToList(),
            Conditions = evaluation.Conditions.OrderBy(c => c.SortOrder).Select(c => c.Description).ToList(),
            Criteria = evaluation.Criteria.OrderBy(c => c.SortOrder).Select(c => c.Description).ToList(),
            Measures = evaluation.Measures
                .OrderBy(measure => measure.SortOrder)
                .Select(measure => new EvaluationContentMeasure(
                    measure.MeasureTypeId,
                    names.MeasureOf(measure.MeasureTypeId).Code,
                    names.MeasureOf(measure.MeasureTypeId).Name,
                    names.RatingOf(measure.RatingLevelId),
                    Text(measure.RatingComment)))
                .ToList(),
            Training = new EvaluationContentTraining
            {
                TrainingDescription = Text(evaluation.Training?.TrainingDescription),
                KnowledgeDescription = Text(evaluation.Training?.KnowledgeDescription),
                DevelopmentDescription = Text(evaluation.Training?.DevelopmentDescription),
                EvaluatorComment = Text(evaluation.Training?.EvaluatorComment),
            },
            GoalsAverage = Number(evaluation.GoalsAverage),
            MeasuresAverage = Number(evaluation.MeasuresAverage),
            OverallAverage = Number(evaluation.OverallAverage),
            DescriptiveRatingName = names.DescriptiveRatingOf(evaluation.DescriptiveRatingId),
        };

    public static EvaluationContent FromJson(string json) =>
        JsonSerializer.Deserialize<EvaluationContent>(json, JsonOptions)
        ?? throw new InvalidOperationException("An evaluation snapshot has no content.");

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>Without trailing zeros: the database returns an entered 30 as 30.00.</summary>
    private static decimal? Number(decimal? value) => value / 1.0000000000000000000000000000m;

    /// <summary>The database keeps microseconds.</summary>
    private static DateTime? Stored(DateTime? value) =>
        value?.AddTicks(-(value.Value.Ticks % TimeSpan.TicksPerMicrosecond));
}

public sealed record EvaluationContentGoal(
    string Description,
    decimal? Weight,
    EvaluationContentRating Rating,
    string? Comment);

/// <param name="Code">The application translates the names of the measures it knows by their code.</param>
public sealed record EvaluationContentMeasure(
    long MeasureTypeId,
    string Code,
    string Name,
    EvaluationContentRating Rating,
    string? Comment);

/// <summary>The value 0 stands for a goal or measure that is not rated yet.</summary>
public sealed record EvaluationContentRating(int Value, string Label);

public sealed record EvaluationContentTraining
{
    public string? TrainingDescription { get; init; }

    public string? KnowledgeDescription { get; init; }

    public string? DevelopmentDescription { get; init; }

    public string? EvaluatorComment { get; init; }
}

/// <summary>The names an evaluation refers to by id, collected as they become known.</summary>
public sealed class EvaluationContentNames
{
    private readonly Dictionary<long, EvaluationContentRating> ratings = [];
    private readonly Dictionary<long, (string Code, string Name)> measures = [];
    private readonly Dictionary<long, string> descriptiveRatings = [];

    /// <summary>Takes the names loaded together with the evaluation.</summary>
    public void AddFrom(EvaluationEntity evaluation) =>
        this.Add(
            evaluation.Goals.Select(goal => goal.RatingLevel)
                .Concat(evaluation.Measures.Select(measure => measure.RatingLevel)),
            evaluation.Measures.Select(measure => measure.MeasureType),
            evaluation.DescriptiveRating is null ? [] : [evaluation.DescriptiveRating]);

    public void Add(
        IEnumerable<RatingLevel> ratingLevels,
        IEnumerable<MeasureType> measureTypes,
        IEnumerable<DescriptiveRating> descriptiveRatings)
    {
        foreach (var level in ratingLevels)
        {
            this.ratings[level.Id] = new EvaluationContentRating(level.Value, level.Label);
        }

        foreach (var type in measureTypes)
        {
            this.measures[type.Id] = (type.Code, type.Name);
        }

        foreach (var rating in descriptiveRatings)
        {
            this.descriptiveRatings[rating.Id] = rating.Name;
        }
    }

    /// <summary>Whether every name the evaluation refers to is known.</summary>
    public bool Cover(EvaluationEntity evaluation) =>
        evaluation.Goals.All(goal => this.ratings.ContainsKey(goal.RatingLevelId))
        && evaluation.Measures.All(measure =>
            this.ratings.ContainsKey(measure.RatingLevelId) && this.measures.ContainsKey(measure.MeasureTypeId))
        && (evaluation.DescriptiveRatingId is not { } id || this.descriptiveRatings.ContainsKey(id));

    internal EvaluationContentRating RatingOf(long id) => this.ratings[id];

    internal (string Code, string Name) MeasureOf(long id) => this.measures[id];

    internal string? DescriptiveRatingOf(long? id) => id is null ? null : this.descriptiveRatings[id.Value];
}
