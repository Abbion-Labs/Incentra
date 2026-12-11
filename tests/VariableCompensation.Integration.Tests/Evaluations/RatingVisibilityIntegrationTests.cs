using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using VariableCompensation.Testing.Common;

namespace VariableCompensation.Integration.Tests.Evaluations;

/// <summary>
/// The employee reads the ratings only while the evaluation is not with its evaluator. Follows one evaluation from
/// a rated draft, through submission, to a return for revision.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public class RatingVisibilityIntegrationTests
{
    private const short Year = 2034;

    /// <summary>Every text entered while rating starts with this, so a response can be searched for it.</summary>
    private const string RatingText = "OCENA";

    private readonly IntegrationTestFixture fixture;

    public RatingVisibilityIntegrationTests(IntegrationTestFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task Employee_ReadsTheRatingsOnlyWhileTheEvaluatorIsNotWorkingOnThem()
    {
        var evaluator = await this.CreateClientAsync(TestCredentials.EvaluatorEmail, TestCredentials.EvaluatorPassword);
        var controller = await this.CreateClientAsync(TestCredentials.ControllerEmail, TestCredentials.ControllerPassword);
        var admin = await this.CreateClientAsync(TestCredentials.AdminEmail, TestCredentials.AdminPassword);
        var employee = await this.CreateClientAsync(TestCredentials.EmployeeEmail, TestCredentials.EmployeePassword);
        var (id, version) = await CreateRatedDraftAsync(evaluator);

        await ShouldReadThePlanOnlyAsync(employee, id, "Draft");
        await ShouldReadTheRatingsAsync(evaluator, id, "Draft");
        await ShouldReadTheRatingsAsync(controller, id, "Draft");
        await ShouldReadTheRatingsAsync(admin, id, "Draft");

        version = await SendAsync(evaluator, HttpMethod.Post, $"/api/evaluations/{id}/submit", new { version });
        await ShouldReadTheRatingsAsync(employee, id, "Submitted");

        await SendAsync(controller, HttpMethod.Post, $"/api/evaluations/{id}/return-for-revision", new
        {
            version,
            revisionComment = "Dopuniti merila",
        });
        var returned = await ShouldReadThePlanOnlyAsync(employee, id, "Returned");
        returned.GetProperty("controllerComment").GetString().Should().Be("Dopuniti merila");
        var history = await employee.GetFromJsonAsync<JsonElement>($"/api/evaluations/{id}/status-history");
        history.EnumerateArray().Select(step => step.GetProperty("toStatus").GetString()).Should().Contain("Returned");
        await ShouldReadTheRatingsAsync(evaluator, id, "Returned");
        await ShouldReadTheRatingsAsync(controller, id, "Returned");
        await ShouldReadTheRatingsAsync(admin, id, "Returned");
    }

    private static async Task<JsonElement> ShouldReadThePlanOnlyAsync(HttpClient client, long id, string status)
    {
        var (detail, listItem, quarter) = await ReadEverywhereAsync(client, id, status);

        foreach (var response in new[] { detail, listItem, quarter })
        {
            response.GetRawText().Should().NotContain(RatingText);
            response.GetProperty("descriptiveRatingName").ValueKind.Should().Be(JsonValueKind.Null);
        }

        detail.GetProperty("overallAverage").ValueKind.Should().Be(JsonValueKind.Null);
        detail.GetProperty("goalsAverage").ValueKind.Should().Be(JsonValueKind.Null);
        detail.GetProperty("measuresAverage").ValueKind.Should().Be(JsonValueKind.Null);
        detail.GetProperty("measures").GetArrayLength().Should().Be(0);
        detail.GetProperty("training").ValueKind.Should().Be(JsonValueKind.Null);
        listItem.GetProperty("overallAverage").ValueKind.Should().Be(JsonValueKind.Null);
        quarter.GetProperty("employeeAverage").ValueKind.Should().Be(JsonValueKind.Null);

        var goal = detail.GetProperty("goals").EnumerateArray().Should().ContainSingle().Subject;
        goal.GetProperty("ratingLevelValue").GetInt32().Should().Be(0);
        goal.GetProperty("description").GetString().Should().Be("Cilj");
        goal.GetProperty("weight").GetDecimal().Should().Be(100m);
        detail.GetProperty("conditions").GetArrayLength().Should().Be(1);
        detail.GetProperty("criteria").GetArrayLength().Should().Be(1);
        detail.GetProperty("evaluatorComment").GetString().Should().Be("Napomena sa razgovora");
        return detail;
    }

    private static async Task ShouldReadTheRatingsAsync(HttpClient client, long id, string status)
    {
        var (detail, listItem, quarter) = await ReadEverywhereAsync(client, id, status);

        detail.GetProperty("overallAverage").GetDecimal().Should().Be(3m);
        detail.GetProperty("descriptiveRatingName").ValueKind.Should().Be(JsonValueKind.String);
        detail.GetProperty("goals")[0].GetProperty("ratingLevelValue").GetInt32().Should().Be(3);
        detail.GetProperty("goals")[0].GetProperty("comment").GetString().Should().Be($"{RatingText} cilj");
        detail.GetProperty("measures")[0].GetProperty("ratingComment").GetString().Should().Be($"{RatingText} merilo");
        detail.GetProperty("training").GetProperty("trainingDescription").GetString().Should().Be($"{RatingText} obuka");
        listItem.GetProperty("overallAverage").GetDecimal().Should().Be(3m);
        quarter.GetProperty("employeeAverage").GetDecimal().Should().Be(3m);
    }

    /// <summary>The evaluation as each endpoint open to the employee returns it.</summary>
    private static async Task<(JsonElement Detail, JsonElement ListItem, JsonElement Quarter)> ReadEverywhereAsync(
        HttpClient client,
        long id,
        string status)
    {
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/evaluations/{id}");
        var list = await client.GetFromJsonAsync<JsonElement>($"/api/evaluations?year={Year}&pageSize=100");
        var benchmarks = await client.GetFromJsonAsync<JsonElement>(
            $"/api/employees/{TestEmployeeIds.Employee}/evaluation-benchmarks");

        var listItem = list.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetInt64() == id);
        var quarter = benchmarks.GetProperty("quarters").EnumerateArray()
            .Single(item => item.GetProperty("evaluationId").GetInt64() == id);
        foreach (var response in new[] { detail, listItem, quarter })
        {
            response.GetProperty("status").GetString().Should().Be(status);
        }

        return (detail, listItem, quarter);
    }

    private static async Task<(long Id, int Version)> CreateRatedDraftAsync(HttpClient evaluator)
    {
        var create = await evaluator.PostAsJsonAsync("/api/evaluations", new
        {
            employeeId = TestEmployeeIds.Employee,
            year = Year,
            quarter = 1,
        });
        create.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt64();
        var version = created.GetProperty("version").GetInt32();

        var ratingLevels = await evaluator.GetFromJsonAsync<JsonElement>("/api/lookups/rating-levels");
        var ratedLevelId = ratingLevels.EnumerateArray()
            .First(level => level.GetProperty("value").GetInt32() == 3)
            .GetProperty("id").GetInt64();
        var measureTypes = await evaluator.GetFromJsonAsync<JsonElement>("/api/lookups/measure-types");
        var measureTypeId = measureTypes.EnumerateArray().First().GetProperty("id").GetInt64();
        var goals = new[]
        {
            new { description = "Cilj", ratingLevelId = ratedLevelId, comment = $"{RatingText} cilj", weight = 100m, sortOrder = 1 },
        };

        version = await SendAsync(evaluator, HttpMethod.Put, $"/api/evaluations/{id}/goals", new { version, goals });
        version = await SendAsync(evaluator, HttpMethod.Put, $"/api/evaluations/{id}/conditions", new
        {
            version,
            conditions = new[] { new { description = "Uslov", sortOrder = 1 } },
        });
        version = await SendAsync(evaluator, HttpMethod.Put, $"/api/evaluations/{id}/criteria", new
        {
            version,
            criteria = new[] { new { description = "Kriterijum", sortOrder = 1 } },
        });
        version = await SendAsync(evaluator, HttpMethod.Put, $"/api/evaluations/{id}/rating-draft", new
        {
            version,
            evaluatorComment = "Napomena sa razgovora",
            conditionsFulfilled = true,
            measures = new[] { new { measureTypeId, ratingLevelId = ratedLevelId, ratingComment = $"{RatingText} merilo", sortOrder = 1 } },
            training = new { trainingDescription = $"{RatingText} obuka" },
        });
        return (id, version);
    }

    /// <summary>Sends a change to the evaluation and returns its new version.</summary>
    private static async Task<int> SendAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        var response = await client.SendAsync(new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32();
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
}
