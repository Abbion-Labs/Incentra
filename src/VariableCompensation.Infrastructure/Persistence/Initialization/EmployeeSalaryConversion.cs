using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;
using VariableCompensation.Application.Abstractions.Security;

namespace VariableCompensation.Infrastructure.Persistence.Initialization;

/// <summary>
/// Salaries used to be points and an encrypted pay per point. This replaces the two with their product, which a
/// migration cannot do on its own because only the application has the key. Once the migration that drops the old
/// columns is applied, it does nothing.
/// </summary>
public sealed class EmployeeSalaryConversion(
    AppDbContext context,
    Func<ISensitiveDataEncryptionService> createEncryptionService,
    ILogger<EmployeeSalaryConversion> logger)
{
    public const string AddSalaryMigration = "20261211192832_AddEncryptedSalary";
    public const string DropPointsMigration = "20261211192922_ReplacePointsWithSalary";

    public async Task RunAsync()
    {
        var pending = (await context.Database.GetPendingMigrationsAsync()).ToHashSet();
        if (!pending.Contains(DropPointsMigration))
        {
            return;
        }

        var migrator = context.GetService<IMigrator>();
        if (pending.Contains(AddSalaryMigration))
        {
            await migrator.MigrateAsync(AddSalaryMigration);
        }

        // Converting and dropping the old columns succeed or fail together, and the lock keeps an instance of the
        // previous version from changing a salary in between.
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.Database.ExecuteSqlRawAsync("LOCK TABLE employee_salaries IN ACCESS EXCLUSIVE MODE;");

        var salaries = await context.Database
            .SqlQueryRaw<PointsSalary>("""SELECT "Id", "Points", "EncryptedSalaryPerPoint" FROM employee_salaries""")
            .ToListAsync();
        if (salaries.Count > 0)
        {
            await this.ConvertAsync(salaries);
        }

        await migrator.MigrateAsync(DropPointsMigration);
        await transaction.CommitAsync();

        logger.LogInformation("Converted {Count} salaries from points and pay per point to one salary", salaries.Count);
    }

    private async Task ConvertAsync(IReadOnlyList<PointsSalary> salaries)
    {
        // Creating the service fails without a key, which the application can otherwise start without.
        var encryptionService = createEncryptionService();
        foreach (var salary in salaries)
        {
            var encryptedSalary = encryptionService.EncryptDecimal(
                salary.Points * DecryptSalaryPerPoint(encryptionService, salary));
            await context.Database.ExecuteSqlAsync(
                $"""UPDATE employee_salaries SET "EncryptedSalary" = {encryptedSalary} WHERE "Id" = {salary.Id}""");
        }
    }

    private static decimal DecryptSalaryPerPoint(ISensitiveDataEncryptionService encryptionService, PointsSalary salary)
    {
        try
        {
            return encryptionService.DecryptDecimal(salary.EncryptedSalaryPerPoint);
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"The pay per point of salary {salary.Id} cannot be decrypted, so no salary was converted. "
                + "Check that SalaryEncryption:Key is the key the salaries were encrypted with.",
                exception);
        }
    }

    private sealed class PointsSalary
    {
        public long Id { get; init; }

        public int Points { get; init; }

        public byte[] EncryptedSalaryPerPoint { get; init; } = [];
    }
}
