using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VariableCompensation.Application.Abstractions.Security;
using VariableCompensation.Domain.Entities.Evaluation;
using VariableCompensation.Domain.Entities.Hr;
using VariableCompensation.Domain.Entities.Lookup;
using VariableCompensation.Domain.Enums;
using VariableCompensation.Infrastructure.Persistence;
using VariableCompensation.Testing.Common;

namespace VariableCompensation.Integration.Tests.Evaluations;

/// <summary>Every save of an evaluation stays readable, and is used for nothing but reading.</summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public class EvaluationHistoryIntegrationTests
{
    private static readonly DateTime OldCreatedAt = new(2021, 1, 5, 9, 30, 0, DateTimeKind.Utc);

    private readonly IntegrationTestFixture fixture;

    public EvaluationHistoryIntegrationTests(IntegrationTestFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task EverySaveThatChangesSomething_AddsOneVersion_AndTheEarlierOnesStay()
    {
        var evaluator = await this.CreateClientAsync(TestCredentials.EvaluatorEmail, TestCredentials.EvaluatorPassword);
        var controller = await this.CreateClientAsync(TestCredentials.ControllerEmail, TestCredentials.ControllerPassword);
        var lookups = await this.LookupsAsync();
        var employeeId = await this.AddEmployeeAsync();

        var created = await SendAsync(evaluator.PostAsJsonAsync("/api/evaluations", new { employeeId, year = 2023, quarter = 1 }));
        var id = created.GetProperty("id").GetInt64();
        (await HistoryAsync(evaluator, id)).Should().BeEmpty("nothing has been entered yet");
        (await CreatedAtAsync(evaluator, id)).Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        // The plan.
        var evaluation = await SendAsync(evaluator.PutAsJsonAsync($"/api/evaluations/{id}/planning-draft", new
        {
            version = Version(created),
            conversationAt = "2023-01-10T09:00:00Z",
            evaluatorComment = (string?)null,
            conditionsNotMetComment = (string?)null,
            conditionsFulfilled = true,
            goals = new[]
            {
                new { description = "Prvi cilj", weight = 30m, sortOrder = 1 },
                new { description = "Drugi cilj", weight = 70m, sortOrder = 2 },
            },
            conditions = new[] { new { description = "Uslov", sortOrder = 1 } },
            criteria = new[] { new { description = "Kriterijum", sortOrder = 1 } },
        }));

        // The ratings, then the same ratings again, then submitting.
        evaluation = await RateAsync(evaluator, evaluation, lookups, rating: 3, "Prvi komentar");
        evaluation = await RateAsync(evaluator, evaluation, lookups, rating: 3, "Prvi komentar");
        evaluation = await SendAsync(evaluator.PostAsJsonAsync($"/api/evaluations/{id}/submit", new { version = Version(evaluation) }));
        (await HistoryAsync(evaluator, id)).Should().HaveCount(2, "neither an unchanged save nor submitting says anything new");

        // Returned, changed and sent again.
        evaluation = await SendAsync(controller.PostAsJsonAsync($"/api/evaluations/{id}/start-review", new { version = Version(evaluation) }));
        evaluation = await SendAsync(controller.PostAsJsonAsync(
            $"/api/evaluations/{id}/return-for-revision",
            new { version = Version(evaluation), revisionComment = "Dopuniti" }));
        evaluation = await RateAsync(evaluator, evaluation, lookups, rating: 5, comment: null);
        await SendAsync(evaluator.PostAsJsonAsync($"/api/evaluations/{id}/submit", new { version = Version(evaluation) }));

        var history = await HistoryAsync(controller, id);
        history.Select(v => v.GetProperty("number").GetInt32()).Should().Equal(3, 2, 1);
        history.Select(v => v.GetProperty("status").GetString()).Should().Equal("Returned", "Draft", "Draft");
        history.Select(v => v.GetProperty("savedByName").GetString()).Should().OnlyContain(name => name == "Jovan Ocenjivač");
        history.Select(v => v.GetProperty("statusChanges").EnumerateArray().Select(c => c.GetProperty("toStatus").GetString()))
            .Should().BeEquivalentTo(
                new[] { new[] { "Submitted" }, ["Submitted", "UnderReview", "Returned"], [] },
                options => options.WithStrictOrdering());

        var contents = history.Select(v => v.GetProperty("content")).ToList();
        contents.Select(c => c.GetProperty("goals").EnumerateArray().Select(g => g.GetProperty("rating").GetProperty("value").GetInt32()))
            .Should().BeEquivalentTo(new[] { new[] { 5, 5 }, [3, 3], [0, 0] }, options => options.WithStrictOrdering());
        contents.Select(c => c.GetProperty("goals")[0].GetProperty("comment").GetString())
            .Should().Equal(null, "Prvi komentar", null);
        contents.Select(c => c.GetProperty("overallAverage").ToString()).Should().Equal("5", "3", string.Empty);
        contents.Should().OnlyContain(c =>
            c.GetProperty("goals")[0].GetProperty("description").GetString() == "Prvi cilj"
            && c.GetProperty("goals")[0].GetProperty("weight").GetDecimal() == 30m
            && c.GetProperty("conditions")[0].GetString() == "Uslov"
            && c.GetProperty("criteria")[0].GetString() == "Kriterijum");
    }

    [Fact]
    public async Task EvaluationFromBeforeTheHistory_KeepsWhatItSaidBeforeItsFirstChange()
    {
        var evaluator = await this.CreateClientAsync(TestCredentials.EvaluatorEmail, TestCredentials.EvaluatorPassword);
        var lookups = await this.LookupsAsync();
        var id = await this.AddEvaluationAsync(await this.AddEmployeeAsync(), EvaluationStatus.Returned, lookups);
        (await HistoryAsync(evaluator, id)).Should().BeEmpty();
        (await CreatedAtAsync(evaluator, id)).Should().Be(OldCreatedAt);

        var evaluation = await evaluator.GetFromJsonAsync<JsonElement>($"/api/evaluations/{id}");
        await RateAsync(evaluator, evaluation, lookups, rating: 2, "Novi komentar");

        var history = await HistoryAsync(evaluator, id);
        history.Select(v => v.GetProperty("content").GetProperty("goals")[0].GetProperty("rating").GetProperty("value").GetInt32())
            .Should().Equal(2, 4);
        history.Select(v => v.GetProperty("savedByName").GetString()).Should().Equal("Jovan Ocenjivač", null);
        (await CreatedAtAsync(evaluator, id)).Should().Be(OldCreatedAt, "saving does not move the creation date");
    }

    [Fact]
    public async Task RefusedSave_AddsNoVersion()
    {
        var evaluator = await this.CreateClientAsync(TestCredentials.EvaluatorEmail, TestCredentials.EvaluatorPassword);
        var lookups = await this.LookupsAsync();
        var id = await this.AddEvaluationAsync(await this.AddEmployeeAsync(), EvaluationStatus.Draft, lookups);
        var evaluation = await evaluator.GetFromJsonAsync<JsonElement>($"/api/evaluations/{id}");
        await RateAsync(evaluator, evaluation, lookups, rating: 2, "Prvi");

        var late = await RateRequestAsync(evaluator, evaluation, lookups, rating: 5, "Zakasneli");

        late.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await HistoryAsync(evaluator, id)).Should().HaveCount(2);
    }

    [Fact]
    public async Task History_IsNotForTheEmployee_AndCannotBeWritten()
    {
        var evaluator = await this.CreateClientAsync(TestCredentials.EvaluatorEmail, TestCredentials.EvaluatorPassword);
        var employee = await this.CreateClientAsync(TestCredentials.EmployeeEmail, TestCredentials.EmployeePassword);
        var payroll = await this.CreateClientAsync(TestCredentials.PayrollEmail, TestCredentials.PayrollPassword);
        var admin = await this.CreateClientAsync(TestCredentials.AdminEmail, TestCredentials.AdminPassword);
        var id = await this.AddEvaluationAsync(TestEmployeeIds.Employee, EvaluationStatus.Draft, await this.LookupsAsync());
        var url = $"/api/evaluations/{id}/snapshots";

        (await evaluator.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await employee.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await payroll.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await this.fixture.Factory.CreateClient().GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        foreach (var client in new[] { evaluator, admin })
        {
            (await client.PostAsJsonAsync(url, new { })).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
            (await client.PutAsJsonAsync(url, new { })).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
            (await client.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        }
    }

    [Fact]
    public async Task Database_RefusesToChangeAVersion_AndDeletesItOnlyWithItsEvaluation()
    {
        var id = await this.AddEvaluationAsync(await this.AddEmployeeAsync(), EvaluationStatus.Draft, await this.LookupsAsync());
        await this.AddSnapshotAsync(id);

        await this.WithContextAsync(async context =>
        {
            var snapshots = context.Set<EvaluationSnapshot>().Where(s => s.EvaluationId == id);

            var update = () => snapshots.ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Content, "{}"));
            var delete = () => snapshots.ExecuteDeleteAsync();
            await update.Should().ThrowAsync<PostgresException>();
            await delete.Should().ThrowAsync<PostgresException>();
            (await snapshots.CountAsync()).Should().Be(1);

            await context.Evaluations.Where(e => e.Id == id).ExecuteDeleteAsync();
            (await snapshots.CountAsync()).Should().Be(0);
        });
    }

    [Fact]
    public async Task CalculationAnalyticsAndLists_AreTheSameWhateverTheHistorySays()
    {
        const short year = 2022;
        var payroll = await this.CreateClientAsync(TestCredentials.PayrollEmail, TestCredentials.PayrollPassword);
        var evaluator = await this.CreateClientAsync(TestCredentials.EvaluatorEmail, TestCredentials.EvaluatorPassword);
        var lookups = await this.LookupsAsync();
        var unitId = await this.AddUnitAsync();
        var evaluationIds = new List<long>();
        foreach (var salary in new[] { 40_000m, 90_000m })
        {
            evaluationIds.Add(await this.AddEvaluationAsync(
                await this.AddEmployeeAsync(unitId, salary), EvaluationStatus.Approved, lookups, year));
        }

        var parameters = await SendAsync(payroll.PostAsJsonAsync("/api/compensation-parameters", new
        {
            organizationUnitId = unitId,
            year,
            monetaryPool = 100_000m,
            currency = "RSD",
            acceptablePerformanceRating = 3.0m,
            upperLimitCoefficient = 0.25m,
            dependencyWeight = 0.5m,
            exponent = 1.0m,
            allowNegativeVariable = false,
        }));
        var parametersId = parameters.GetProperty("id").GetInt64();

        async Task<string[]> EverythingAsync()
        {
            await SendAsync(payroll.PostAsJsonAsync($"/api/compensation-parameters/{parametersId}/calculate", new { isFinal = false }));
            var results = await this.ResultsAsync(parametersId);
            results.Should().HaveCount(2);
            return
            [
                .. results,
                await evaluator.GetStringAsync($"/api/analytics/evaluator?year={year}"),
                await evaluator.GetStringAsync($"/api/evaluations?year={year}&pageSize=100"),
                await evaluator.GetStringAsync($"/api/evaluations/{evaluationIds[0]}"),
            ];
        }

        var before = await EverythingAsync();
        foreach (var id in evaluationIds)
        {
            await this.AddSnapshotAsync(id);
        }

        (await EverythingAsync()).Should().Equal(before);
    }

    private static async Task<JsonElement> RateAsync(
        HttpClient evaluator, JsonElement evaluation, Lookups lookups, int rating, string? comment) =>
        await SendAsync(RateRequestAsync(evaluator, evaluation, lookups, rating, comment));

    private static Task<HttpResponseMessage> RateRequestAsync(
        HttpClient evaluator, JsonElement evaluation, Lookups lookups, int rating, string? comment) =>
        evaluator.PutAsJsonAsync($"/api/evaluations/{evaluation.GetProperty("id").GetInt64()}/rating-draft", new
        {
            version = Version(evaluation),
            conversationAt = evaluation.GetProperty("conversationAt"),
            evaluatorComment = (string?)null,
            conditionsNotMetComment = (string?)null,
            conditionsFulfilled = true,
            goals = evaluation.GetProperty("goals").EnumerateArray().Select(goal => new
            {
                id = goal.GetProperty("id").GetInt64(),
                description = goal.GetProperty("description").GetString(),
                weight = goal.GetProperty("weight"),
                sortOrder = goal.GetProperty("sortOrder").GetInt32(),
                ratingLevelId = lookups.RatingLevels[rating],
                comment,
            }),
            measures = new[] { new { measureTypeId = lookups.MeasureTypeId, ratingLevelId = lookups.RatingLevels[rating], sortOrder = 1 } },
            training = new { trainingDescription = string.Empty },
        });

    private static int Version(JsonElement evaluation) => evaluation.GetProperty("version").GetInt32();

    private static async Task<JsonElement> SendAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static async Task<List<JsonElement>> HistoryAsync(HttpClient client, long evaluationId) =>
        [.. (await ReadAsync(client, evaluationId)).GetProperty("versions").EnumerateArray()];

    private static async Task<DateTime> CreatedAtAsync(HttpClient client, long evaluationId) =>
        (await ReadAsync(client, evaluationId)).GetProperty("createdAt").GetDateTime();

    private static Task<JsonElement> ReadAsync(HttpClient client, long evaluationId) =>
        client.GetFromJsonAsync<JsonElement>($"/api/evaluations/{evaluationId}/snapshots");

    private async Task<List<string>> ResultsAsync(long parametersId)
    {
        List<string> results = [];
        await this.WithContextAsync(async context =>
        {
            var rows = await context.VariableCompensationResults.AsNoTracking()
                .Where(r => r.ParametersId == parametersId)
                .OrderBy(r => r.EmployeeId)
                .Select(r => new { r.EmployeeId, r.Aq, r.NormalizedSalary, r.CompensationPercent, r.NetCompensation, r.MonthlyCompensation })
                .ToListAsync();
            results = rows.Select(r => r.ToString()!).ToList();
        });
        return results;
    }

    private async Task<Lookups> LookupsAsync()
    {
        Lookups? lookups = null;
        await this.WithContextAsync(async context => lookups = new Lookups(
            await context.RatingLevels.ToDictionaryAsync(r => r.Value, r => r.Id),
            (await context.MeasureTypes.FirstAsync()).Id));
        return lookups!;
    }

    private async Task<long> AddUnitAsync()
    {
        var unit = new OrganizationUnit { Name = $"History {Guid.NewGuid():N}", IsActive = true };
        await this.AddAsync(unit);
        return unit.Id;
    }

    private async Task<long> AddEmployeeAsync(long? organizationUnitId = null, decimal? salary = null)
    {
        Employee? employee = null;
        await this.WithContextAsync(async context =>
        {
            employee = new Employee
            {
                FirstName = "Istorija",
                LastName = Guid.NewGuid().ToString("N")[..8],
                OrganizationUnitId = organizationUnitId ?? (await context.OrganizationUnits.FirstAsync()).Id,
                JobPositionId = (await context.JobPositions.FirstAsync()).Id,
                EducationLevelId = (await context.EducationLevels.FirstAsync()).Id,
                EvaluatorEmployeeId = TestEmployeeIds.Evaluator,
                IsActive = true,
            };
            context.Employees.Add(employee);
            if (salary is not null)
            {
                context.EmployeeSalaries.Add(new EmployeeSalary
                {
                    Employee = employee,
                    EncryptedSalary = this.fixture.Factory.Services
                        .GetRequiredService<ISensitiveDataEncryptionService>().EncryptDecimal(salary.Value),
                    EffectiveFrom = new DateOnly(2020, 1, 1),
                });
            }

            await context.SaveChangesAsync();
        });
        return employee!.Id;
    }

    /// <summary>An evaluation rated 4, put into the database directly, as if it came from before the history.</summary>
    private async Task<long> AddEvaluationAsync(
        long employeeId, EvaluationStatus status, Lookups lookups, short year = 2021)
    {
        var evaluation = new Evaluation
        {
            EmployeeId = employeeId,
            EvaluatorEmployeeId = TestEmployeeIds.Evaluator,
            ControllerEmployeeId = TestEmployeeIds.Controller,
            Year = year,
            Quarter = 1,
            Status = status,
            GoalsAverage = 4m,
            MeasuresAverage = 4m,
            OverallAverage = 4m,
            Version = 1,
            CreatedAt = OldCreatedAt,
            UpdatedAt = DateTime.UtcNow.AddDays(-1),
        };
        evaluation.Goals.Add(new EvaluationGoal { Description = "Cilj", RatingLevelId = lookups.RatingLevels[4], SortOrder = 1 });
        evaluation.Measures.Add(new EvaluationMeasure
        {
            MeasureTypeId = lookups.MeasureTypeId,
            RatingLevelId = lookups.RatingLevels[4],
            SortOrder = 1,
        });
        evaluation.Conditions.Add(new EvaluationCondition { Description = "Uslov", SortOrder = 1 });
        evaluation.Criteria.Add(new EvaluationCriterion { Description = "Kriterijum", SortOrder = 1 });
        await this.AddAsync(evaluation);
        return evaluation.Id;
    }

    private Task AddSnapshotAsync(long evaluationId) =>
        this.AddAsync(new EvaluationSnapshot
        {
            EvaluationId = evaluationId,
            Status = "Approved",
            SavedAt = DateTime.UtcNow,
            Content = """{"goals":[{"description":"Cilj","rating":{"value":1,"label":"Ne zadovoljava"}}],"overallAverage":1}""",
        });

    private Task AddAsync(object entity) =>
        this.WithContextAsync(async context =>
        {
            context.Add(entity);
            await context.SaveChangesAsync();
        });

    private async Task WithContextAsync(Func<AppDbContext, Task> action)
    {
        using var scope = this.fixture.Factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<HttpClient> CreateClientAsync(string email, string password)
    {
        var client = this.fixture.Factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private sealed record Lookups(IReadOnlyDictionary<int, long> RatingLevels, long MeasureTypeId);
}
