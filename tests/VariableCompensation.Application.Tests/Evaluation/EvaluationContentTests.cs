using FluentAssertions;
using VariableCompensation.Application.Evaluation.Models;
using VariableCompensation.Domain.Entities.Evaluation;
using VariableCompensation.Domain.Entities.Lookup;
using VariableCompensation.Testing.Common.Builders;
using VariableCompensation.Testing.Common.Fixtures;
using EvaluationEntity = VariableCompensation.Domain.Entities.Evaluation.Evaluation;

namespace VariableCompensation.Application.Tests.Evaluation;

[Trait("Category", "Unit")]
public class EvaluationContentTests
{
    [Fact]
    public void Of_CopiesNamesAndLabels_SoLaterRenamesDoNotReachTheCopy()
    {
        var ratingLevels = RatingLevelsFixture.Create();
        var measureType = new MeasureType { Id = 1, Code = "INITIATIVE", Name = "Inicijativa" };
        var names = new EvaluationContentNames();
        names.Add(ratingLevels, [measureType], []);
        var evaluation = new EvaluationBuilder()
            .AddGoal(RatingLevelsFixture.RatedLevelId(4), 100m, "Cilj")
            .AddMeasure(RatingLevelsFixture.RatedLevelId(3))
            .WithAgreedPlan()
            .Build();

        var json = EvaluationContent.Of(evaluation, names).ToJson();
        ratingLevels.Single(level => level.Value == 4).Label = "Preimenovano";
        measureType.Name = "Preimenovano";

        var copy = EvaluationContent.FromJson(json);
        copy.Goals.Should().Equal(new EvaluationContentGoal("Cilj", 100m, new EvaluationContentRating(4, "Ističe se"), null));
        copy.Measures.Should().Equal(
            new EvaluationContentMeasure(1, "INITIATIVE", "Inicijativa", new EvaluationContentRating(3, "Zadovoljava"), null));
        copy.Conditions.Should().Equal("Uslov");
        copy.Criteria.Should().Equal("Kriterijum");
    }

    [Fact]
    public void Of_IsTheSameForEnteredValuesAndForWhatTheDatabaseReturns()
    {
        var entered = Evaluation(weight: 30m, average: 3.5m, comment: string.Empty, ticks: 3);
        entered.Training = new EvaluationTraining { TrainingDescription = " " };
        var read = Evaluation(weight: 30.00m, average: 3.5000m, comment: null, ticks: 0);

        Json(entered).Should().Be(Json(read));
    }

    [Fact]
    public void Of_DiffersWhenAnythingTheEvaluatorEntersDiffers()
    {
        var changes = new Action<EvaluationEntity>[]
        {
            e => e.ConversationAt = null,
            e => e.EvaluatorComment = "Komentar",
            e => e.ConditionsFulfilled = false,
            e => e.ConditionsNotMetComment = "Komentar",
            e => e.Goals.Single().Description = "Drugi cilj",
            e => e.Goals.Single().Weight = 40m,
            e => e.Goals.Single().RatingLevelId = RatingLevelsFixture.RatedLevelId(5),
            e => e.Goals.Single().Comment = "Komentar",
            e => e.Conditions.Clear(),
            e => e.Criteria.Clear(),
            e => e.Measures.Single().RatingLevelId = RatingLevelsFixture.RatedLevelId(5),
            e => e.Measures.Single().RatingComment = "Komentar",
            e => e.Training = new EvaluationTraining { TrainingDescription = "Obuka" },
            e => e.Training = new EvaluationTraining { KnowledgeDescription = "Znanje" },
            e => e.Training = new EvaluationTraining { DevelopmentDescription = "Razvoj" },
            e => e.Training = new EvaluationTraining { EvaluatorComment = "Komentar" },
            e => e.GoalsAverage = 4m,
            e => e.MeasuresAverage = 4m,
            e => e.OverallAverage = 4m,
            e => e.DescriptiveRatingId = 1,
        };
        var original = Json(Evaluation());

        var results = changes.Select(change =>
        {
            var evaluation = Evaluation();
            change(evaluation);
            return Json(evaluation);
        }).ToList();

        results.Should().OnlyHaveUniqueItems().And.NotContain(original);
    }

    private static EvaluationEntity Evaluation(
        decimal weight = 30m,
        decimal average = 3m,
        string? comment = null,
        int ticks = 0)
    {
        var evaluation = new EvaluationBuilder()
            .AddGoal(RatingLevelsFixture.RatedLevelId(3), weight)
            .AddMeasure(RatingLevelsFixture.RatedLevelId(3))
            .WithAgreedPlan()
            .WithEvaluatorComment(comment)
            .Build();
        evaluation.ConversationAt = new DateTime(2026, 5, 4, 10, 30, 0, DateTimeKind.Utc).AddTicks(ticks);
        evaluation.OverallAverage = average;
        return evaluation;
    }

    private static string Json(EvaluationEntity evaluation)
    {
        var names = new EvaluationContentNames();
        names.Add(
            RatingLevelsFixture.Create(),
            [new MeasureType { Id = 1, Name = "Inicijativa" }],
            [new DescriptiveRating { Id = 1, Name = "Dobar" }]);
        return EvaluationContent.Of(evaluation, names).ToJson();
    }
}
