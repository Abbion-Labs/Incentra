using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using VariableCompensation.Application.Abstractions.Security;
using VariableCompensation.Domain.Entities.Compensation;
using VariableCompensation.Domain.Entities.Hr;
using VariableCompensation.Domain.Entities.Lookup;
using VariableCompensation.Infrastructure.Persistence;
using VariableCompensation.Infrastructure.Persistence.Initialization;
using VariableCompensation.Infrastructure.Security;

namespace VariableCompensation.Integration.Tests.DatabaseInitialization;

/// <summary>
/// Points and the encrypted pay per point become one encrypted salary when the application starts on a database of
/// the previous version.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public class EmployeeSalaryConversionIntegrationTests
{
    private const string PreviousVersion = "20261211145156_MarkReturnedEvaluations";

    private readonly IntegrationTestFixture fixture;
    private readonly AesSensitiveDataEncryptionService encryption = CreateEncryption();

    public EmployeeSalaryConversionIntegrationTests(IntegrationTestFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task Start_ReplacesPointsWithTheirProduct_AndKeepsTheHistoryAndTheCalculatedAmounts()
    {
        await using var context = await this.CreatePreviousVersionAsync();

        await StartAsync(context, this.encryption);

        (await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        var salaries = await context.EmployeeSalaries.AsNoTracking().OrderBy(s => s.Id).ToListAsync();
        salaries.Select(s => this.encryption.DecryptDecimal(s.EncryptedSalary)).Should().Equal(
            20_987.52m, // 17 x 1234.56
            32_592.582m, // 33 x 987.654
            60_000m); // 60 x 1000
        salaries.Select(s => (s.EffectiveFrom, s.EffectiveTo, s.Version)).Should().Equal(
            (new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), 1),
            (new DateOnly(2026, 1, 1), null, 0),
            (new DateOnly(2025, 1, 1), null, 0));

        var results = await context.VariableCompensationResults.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
        results.Select(r => r.FixedSalary).Should().Equal(20_987.52m, 60_000m);
        results.Select(r => r.NormalizedSalary).Should().Equal(0.349792m, 1m);
        results.Select(r => (r.NetCompensation, r.MonthlyCompensation, r.CompensationPercent, r.Aq)).Should().Equal(
            (12_000m, 1_000m, 0.047647m, 0.5m),
            (36_000m, 3_000m, 0.05m, 1.5m));
        results.Should().OnlyContain(r => r.FormulaVersion == "v2-diploma");
    }

    [Fact]
    public async Task Start_OnceConverted_ChangesNothing()
    {
        await using var context = await this.CreatePreviousVersionAsync();
        await StartAsync(context, this.encryption);
        var converted = await context.EmployeeSalaries.AsNoTracking().OrderBy(s => s.Id).Select(s => s.EncryptedSalary).ToListAsync();

        await StartAsync(context, this.encryption);

        (await context.EmployeeSalaries.AsNoTracking().OrderBy(s => s.Id).Select(s => s.EncryptedSalary).ToListAsync())
            .Should().BeEquivalentTo(converted, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task MigrationsAlone_RefuseToDropSalariesThatAreNotConverted()
    {
        await using var context = await this.CreatePreviousVersionAsync();

        var migrate = () => context.Database.MigrateAsync();

        (await migrate.Should().ThrowAsync<PostgresException>())
            .Which.MessageText.Should().Contain("points and pay per point");
        (await this.PointsSalariesAsync(context)).Should().Equal((17, 1234.56m), (33, 987.654m), (60, 1000m));

        // Starting the application afterwards picks up from there.
        await StartAsync(context, this.encryption);
        (await context.EmployeeSalaries.CountAsync()).Should().Be(3);
    }

    [Fact]
    public async Task Start_WithAnotherKey_FailsAndLeavesTheSalariesAsTheyWere()
    {
        await using var context = await this.CreatePreviousVersionAsync();

        var start = () => StartAsync(context, CreateEncryption());

        (await start.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("SalaryEncryption:Key");
        (await this.PointsSalariesAsync(context)).Should().Equal((17, 1234.56m), (33, 987.654m), (60, 1000m));
    }

    [Fact]
    public async Task Start_WithoutAKey_WorksWhenThereAreNoSalariesToConvert()
    {
        await using var context = await this.CreateEmptyPreviousVersionAsync();

        await StartAsync(context, CreateEncryptionWithoutKey);
        await StartAsync(context, CreateEncryptionWithoutKey);

        (await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Start_WithoutAKey_FailsAndLeavesTheSalariesAsTheyWere()
    {
        await using var context = await this.CreatePreviousVersionAsync();

        var start = () => StartAsync(context, CreateEncryptionWithoutKey);

        (await start.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("SalaryEncryption:Key");
        (await this.PointsSalariesAsync(context)).Should().Equal((17, 1234.56m), (33, 987.654m), (60, 1000m));
    }

    [Fact]
    public async Task Down_KeepsTheSalaryAsOnePoint()
    {
        await using var context = await this.CreatePreviousVersionAsync();
        await StartAsync(context, this.encryption);

        await context.GetService<IMigrator>().MigrateAsync(PreviousVersion);

        (await this.PointsSalariesAsync(context)).Should().Equal((1, 20_987.52m), (1, 32_592.582m), (1, 60_000m));
        (await context.Database
                .SqlQuery<decimal>($"""SELECT "Points" * "SalaryPointsValue" AS "Value" FROM variable_compensation_results ORDER BY "Id" """)
                .ToListAsync())
            .Should().Equal(20_987.52m, 60_000m);

        await StartAsync(context, this.encryption);
        (await context.EmployeeSalaries.AsNoTracking().OrderBy(s => s.Id).ToListAsync())
            .Select(s => this.encryption.DecryptDecimal(s.EncryptedSalary))
            .Should().Equal(20_987.52m, 32_592.582m, 60_000m);
    }

    private static AesSensitiveDataEncryptionService CreateEncryption() => new(
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SalaryEncryption:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            })
            .Build());

    private static AesSensitiveDataEncryptionService CreateEncryptionWithoutKey() =>
        new(new ConfigurationBuilder().Build());

    private static Task StartAsync(AppDbContext context, AesSensitiveDataEncryptionService encryptionService) =>
        StartAsync(context, () => encryptionService);

    private static async Task StartAsync(AppDbContext context, Func<ISensitiveDataEncryptionService> createEncryptionService)
    {
        var initializator = new DbInitializator(
            new OnStartDbInitPolicy(),
            context,
            new EmployeeSalaryConversion(context, createEncryptionService, NullLogger<EmployeeSalaryConversion>.Instance),
            new DatabaseSeeder(context),
            Options.Create(new DbInitOptions { Seed = false }),
            NullLogger<DbInitializator>.Instance);
        await initializator.InitializeAsync();
    }

    private async Task<List<(int Points, decimal SalaryPerPoint)>> PointsSalariesAsync(AppDbContext context)
    {
        var rows = await context.Database
            .SqlQuery<PointsSalary>($"""SELECT "Id", "Points", "EncryptedSalaryPerPoint" FROM employee_salaries ORDER BY "Id" """)
            .ToListAsync();
        return rows.Select(r => (r.Points, this.encryption.DecryptDecimal(r.EncryptedSalaryPerPoint))).ToList();
    }

    private async Task<AppDbContext> CreateEmptyPreviousVersionAsync()
    {
        var database = $"salaries_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(this.fixture.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE {database};", connection);
            await command.ExecuteNonQueryAsync();
        }

        var connectionString = new NpgsqlConnectionStringBuilder(this.fixture.ConnectionString) { Database = database }
            .ConnectionString;
        var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);
        await context.GetService<IMigrator>().MigrateAsync(PreviousVersion);
        return context;
    }

    /// <summary>
    /// A database of the previous version with an employee whose salary changed once, another one with a single
    /// salary, and a calculation for both.
    /// </summary>
    private async Task<AppDbContext> CreatePreviousVersionAsync()
    {
        var context = await this.CreateEmptyPreviousVersionAsync();
        var unit = new OrganizationUnit { Name = "Prodaja", IsActive = true };
        var position = new JobPosition { Name = "Referent", SortOrder = 1, IsActive = true };
        var education = new EducationLevel { Name = "Master", SortOrder = 1, IsActive = true };
        context.AddRange(unit, position, education);
        await context.SaveChangesAsync();

        Employee NewEmployee(string lastName) => new()
        {
            FirstName = "Ana",
            LastName = lastName,
            OrganizationUnitId = unit.Id,
            JobPositionId = position.Id,
            EducationLevelId = education.Id,
            IsActive = true,
        };
        var ana = NewEmployee("Anić");
        var bora = NewEmployee("Borić");
        var parameters = new VariableCompensationParameters
        {
            OrganizationUnitId = unit.Id,
            Year = 2025,
            MonetaryPool = 48_000m,
            DependencyWeight = 1m,
            Exponent = 1m,
        };
        context.AddRange(ana, bora, parameters);
        await context.SaveChangesAsync();

        await this.InsertSalaryAsync(context, ana.Id, 17, 1234.56m, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), version: 1);
        await this.InsertSalaryAsync(context, ana.Id, 33, 987.654m, new DateOnly(2026, 1, 1), effectiveTo: null, version: 0);
        await this.InsertSalaryAsync(context, bora.Id, 60, 1000m, new DateOnly(2025, 1, 1), effectiveTo: null, version: 0);

        await InsertResultAsync(context, ana.Id, parameters.Id, 17, 1234.56m, 0.283333m, 0.5m, 12_000m, 0.047647m);
        await InsertResultAsync(context, bora.Id, parameters.Id, 60, 1000m, 1m, 1.5m, 36_000m, 0.05m);
        return context;
    }

    private Task InsertSalaryAsync(
        AppDbContext context,
        long employeeId,
        int points,
        decimal salaryPerPoint,
        DateOnly effectiveFrom,
        DateOnly? effectiveTo,
        int version)
    {
        var encrypted = this.encryption.EncryptDecimal(salaryPerPoint);
        return context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO employee_salaries
                ("EmployeeId", "Points", "EncryptedSalaryPerPoint", "KeyVersion", "Currency", "EffectiveFrom", "EffectiveTo", "CreatedAt", "UpdatedAt", "Version")
            VALUES ({employeeId}, {points}, {encrypted}, 1, 'RSD', {effectiveFrom}, {effectiveTo}, now(), now(), {version})
            """);
    }

    private static Task InsertResultAsync(
        AppDbContext context,
        long employeeId,
        long parametersId,
        int points,
        decimal salaryPointsValue,
        decimal normalizedPoints,
        decimal aq,
        decimal net,
        decimal percent) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO variable_compensation_results
                ("EmployeeId", "ParametersId", "Year", "GoalsAverage", "MeasuresAverage", "OverallAverage", "Points", "SalaryPointsValue",
                 "Weight", "ZScore", "NormalizedZScore", "NormalizedPoints", "CompensationWithoutSalary", "Aq", "NetCompensation",
                 "QuarterlyCompensation", "MonthlyCompensation", "CompensationPercent", "FormulaVersion", "CalculatedAt", "IsFinal")
            VALUES ({employeeId}, {parametersId}, 2025, 4, 4, 4, {points}, {salaryPointsValue},
                 1, 0, 0, {normalizedPoints}, {net}, {aq}, {net},
                 {net / 4}, {net / 12}, {percent}, 'v2-diploma', now(), true)
            """);

    private sealed class PointsSalary
    {
        public long Id { get; init; }

        public int Points { get; init; }

        public byte[] EncryptedSalaryPerPoint { get; init; } = [];
    }
}
