using EvaluationEntity = VariableCompensation.Domain.Entities.Evaluation.Evaluation;
using VariableCompensation.Application.Evaluation.Models;
using VariableCompensation.Application.Evaluation.Services;
using VariableCompensation.Domain.Entities.Evaluation;
using VariableCompensation.Domain.Entities.Lookup;

namespace VariableCompensation.Application.Evaluation;

internal static class EvaluationMappings
{
    /// <param name="entity">The evaluation.</param>
    /// <param name="hideRatings">
    /// Leaves out everything the evaluator enters while rating, as if nothing were rated yet. See
    /// <see cref="EvaluationAccessService.AreRatingsHiddenAsync"/>.
    /// </param>
    public static EvaluationSummaryResponse ToSummary(EvaluationEntity entity, bool hideRatings = false) =>
        new()
        {
            Id = entity.Id,
            EmployeeId = entity.EmployeeId,
            EmployeeFullName = entity.Employee.FullName,
            OrganizationUnitName = entity.Employee.OrganizationUnit?.Name ?? string.Empty,
            EvaluatorEmployeeId = entity.EvaluatorEmployeeId,
            EvaluatorFullName = entity.Evaluator.FullName,
            ControllerEmployeeId = entity.ControllerEmployeeId,
            ControllerFullName = entity.Controller?.FullName,
            Year = entity.Year,
            Quarter = entity.Quarter,
            Status = entity.Status.ToString(),
            OverallAverage = hideRatings ? null : entity.OverallAverage,
            DescriptiveRatingName = hideRatings ? null : entity.DescriptiveRating?.Name,
            SubmittedAt = entity.SubmittedAt,
            ApprovedAt = entity.ApprovedAt,
            Version = entity.Version,
            GoalCount = entity.Goals.Count,
            GoalsPlanningComplete = EvaluationPlanningRules.IsGoalsPlanningComplete(entity),
            HasIncompleteRatings = hideRatings
                ? entity.Goals.Count > 0
                : entity.ConditionsFulfilled && (
                    entity.Goals.Any(g => g.RatingLevel?.Value == RatingLevelRules.NotRatedValue)
                    || entity.Measures.Any(m => m.RatingLevel?.Value == RatingLevelRules.NotRatedValue)
                    || (entity.Goals.Count > 0 && entity.Measures.Count == 0)),
            ControllerComment = entity.ControllerComment,
            ControllerViewedAt = entity.ControllerViewedAt,
            ConditionsFulfilled = hideRatings || entity.ConditionsFulfilled,
            ExcludedFromCompensation = !hideRatings && entity.ExcludedFromCompensation
        };

    /// <inheritdoc cref="ToSummary"/>
    public static EvaluationDetailResponse ToDetail(EvaluationEntity entity, bool hideRatings = false)
    {
        var summary = ToSummary(entity, hideRatings);
        return new EvaluationDetailResponse
        {
            Id = summary.Id,
            EmployeeId = summary.EmployeeId,
            EmployeeFullName = summary.EmployeeFullName,
            OrganizationUnitName = summary.OrganizationUnitName,
            EvaluatorEmployeeId = summary.EvaluatorEmployeeId,
            EvaluatorFullName = summary.EvaluatorFullName,
            ControllerEmployeeId = summary.ControllerEmployeeId,
            ControllerFullName = summary.ControllerFullName,
            Year = summary.Year,
            Quarter = summary.Quarter,
            Status = summary.Status,
            OverallAverage = summary.OverallAverage,
            DescriptiveRatingName = summary.DescriptiveRatingName,
            SubmittedAt = summary.SubmittedAt,
            ApprovedAt = summary.ApprovedAt,
            Version = summary.Version,
            GoalCount = summary.GoalCount,
            GoalsPlanningComplete = summary.GoalsPlanningComplete,
            HasIncompleteRatings = summary.HasIncompleteRatings,
            ControllerViewedAt = summary.ControllerViewedAt,
            ConditionsFulfilled = summary.ConditionsFulfilled,
            ExcludedFromCompensation = summary.ExcludedFromCompensation,
            GoalsAverage = hideRatings ? null : entity.GoalsAverage,
            MeasuresAverage = hideRatings ? null : entity.MeasuresAverage,
            DescriptiveRatingId = hideRatings ? null : entity.DescriptiveRatingId,
            ConversationAt = entity.ConversationAt,
            ReviewedAt = entity.ReviewedAt,
            // Entered with the plan, as the note on the conversation with the employee.
            EvaluatorComment = entity.EvaluatorComment,
            ConditionsNotMetComment = hideRatings ? null : entity.ConditionsNotMetComment,
            ControllerComment = entity.ControllerComment,
            RejectionReason = entity.RejectionReason,
            Goals = entity.Goals.OrderBy(g => g.SortOrder).Select(g => ToGoal(g, hideRatings)).ToList(),
            Measures = hideRatings ? [] : entity.Measures.OrderBy(m => m.SortOrder).Select(ToMeasure).ToList(),
            Criteria = entity.Criteria.OrderBy(c => c.SortOrder).Select(ToCriterion).ToList(),
            Conditions = entity.Conditions.OrderBy(c => c.SortOrder).Select(ToCondition).ToList(),
            Training = hideRatings || entity.Training is null ? null : ToTraining(entity.Training)
        };
    }

    public static EvaluationGoalResponse ToGoal(EvaluationGoal entity, bool hideRating = false) =>
        new()
        {
            Id = entity.Id,
            Description = entity.Description,
            RatingLevelId = hideRating ? 0 : entity.RatingLevelId,
            RatingLevelValue = hideRating ? 0 : entity.RatingLevel?.Value ?? 0,
            RatingLevelLabel = hideRating ? string.Empty : entity.RatingLevel?.Label ?? string.Empty,
            Comment = hideRating ? null : entity.Comment,
            Weight = entity.Weight,
            SortOrder = entity.SortOrder
        };

    public static EvaluationMeasureResponse ToMeasure(EvaluationMeasure entity) =>
        new()
        {
            Id = entity.Id,
            MeasureTypeId = entity.MeasureTypeId,
            MeasureTypeName = entity.MeasureType?.Name ?? string.Empty,
            MeasureTypeCode = entity.MeasureType?.Code ?? string.Empty,
            RatingComment = entity.RatingComment,
            RatingLevelId = entity.RatingLevelId,
            RatingLevelValue = entity.RatingLevel?.Value ?? 0,
            RatingLevelLabel = entity.RatingLevel?.Label ?? string.Empty,
            SortOrder = entity.SortOrder
        };

    public static EvaluationCriterionResponse ToCriterion(EvaluationCriterion entity) =>
        new() { Id = entity.Id, Description = entity.Description, SortOrder = entity.SortOrder };

    public static EvaluationConditionResponse ToCondition(EvaluationCondition entity) =>
        new() { Id = entity.Id, Description = entity.Description, SortOrder = entity.SortOrder };

    public static EvaluationTrainingResponse ToTraining(EvaluationTraining entity) =>
        new()
        {
            Id = entity.Id,
            TrainingDescription = entity.TrainingDescription,
            KnowledgeDescription = entity.KnowledgeDescription,
            DevelopmentDescription = entity.DevelopmentDescription,
            EvaluatorComment = entity.EvaluatorComment
        };

    public static EvaluationStatusHistoryResponse ToStatusHistory(EvaluationStatusHistory entity) =>
        new()
        {
            Id = entity.Id,
            FromStatus = entity.FromStatus,
            ToStatus = entity.ToStatus,
            ChangedByUserId = entity.ChangedByUserId,
            ChangedByRoleCode = entity.ChangedByRoleCode,
            Comment = entity.Comment,
            ChangedAt = entity.ChangedAt
        };

    public static RatingLevelResponse ToRatingLevel(RatingLevel entity) =>
        new()
        {
            Id = entity.Id,
            Value = entity.Value,
            Label = entity.Label,
            Description = entity.Description
        };

    public static DescriptiveRatingResponse ToDescriptiveRating(DescriptiveRating entity) =>
        new()
        {
            Id = entity.Id,
            Version = entity.Version,
            Code = entity.Code,
            Name = entity.Name,
            MinAverage = entity.MinAverage,
            MaxAverage = entity.MaxAverage,
            SortOrder = entity.SortOrder,
            IsActive = entity.IsActive,
            RecommendedShare = entity.RecommendedShare,
        };

    public static MeasureTypeResponse ToMeasureType(MeasureType entity) =>
        new()
        {
            Id = entity.Id,
            Code = entity.Code,
            Name = entity.Name,
            Description = entity.Description,
            SortOrder = entity.SortOrder
        };
}
