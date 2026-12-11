using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VariableCompensation.Infrastructure.Migrations
{
    /// <summary>
    /// One salary instead of points and pay per point. Pay per point is encrypted, so the product for
    /// <c>employee_salaries</c> is worked out by <c>EmployeeSalaryConversion</c> when the application starts; this
    /// migration refuses to drop the old columns while any salary is still without it. Calculated results keep every
    /// amount: their salary is the product that was shown all along.
    /// </summary>
    public partial class ReplacePointsWithSalary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM employee_salaries WHERE "EncryptedSalary" IS NULL) THEN
                        RAISE EXCEPTION 'Some salaries are still stored as points and pay per point.'
                            USING HINT = 'Start the application: it encrypts points x pay per point as one salary and then applies this migration. dotnet ef database update cannot do that.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "EncryptedSalaryPerPoint",
                table: "employee_salaries");

            migrationBuilder.DropColumn(
                name: "Points",
                table: "employee_salaries");

            migrationBuilder.AlterColumn<byte[]>(
                name: "EncryptedSalary",
                table: "employee_salaries",
                type: "bytea",
                nullable: false,
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true);

            migrationBuilder.RenameColumn(
                name: "SalaryPointsValue",
                table: "variable_compensation_results",
                newName: "FixedSalary");

            migrationBuilder.RenameColumn(
                name: "NormalizedPoints",
                table: "variable_compensation_results",
                newName: "NormalizedSalary");

            // The normalized salary compares with the highest one in the same calculation. The z-scores and Aq stay as
            // they are: they explain the amounts, which the formula version of the row says were weighted by points.
            migrationBuilder.Sql(
                """
                UPDATE variable_compensation_results
                SET "FixedSalary" = "Points" * "FixedSalary";

                UPDATE variable_compensation_results AS r
                SET "NormalizedSalary" = round(r."FixedSalary" / highest."FixedSalary", 6)
                FROM (
                    SELECT "ParametersId", max("FixedSalary") AS "FixedSalary"
                    FROM variable_compensation_results
                    GROUP BY "ParametersId") AS highest
                WHERE highest."ParametersId" = r."ParametersId"
                  AND highest."FixedSalary" > 0;
                """);

            migrationBuilder.DropColumn(
                name: "Points",
                table: "variable_compensation_results");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The split into points and pay per point is gone. One point worth the whole salary keeps their product,
            // and with it the salary, the same.
            migrationBuilder.AddColumn<int>(
                name: "Points",
                table: "variable_compensation_results",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.Sql("""ALTER TABLE variable_compensation_results ALTER COLUMN "Points" DROP DEFAULT;""");

            migrationBuilder.RenameColumn(
                name: "NormalizedSalary",
                table: "variable_compensation_results",
                newName: "NormalizedPoints");

            migrationBuilder.RenameColumn(
                name: "FixedSalary",
                table: "variable_compensation_results",
                newName: "SalaryPointsValue");

            migrationBuilder.AlterColumn<byte[]>(
                name: "EncryptedSalary",
                table: "employee_salaries",
                type: "bytea",
                nullable: true,
                oldClrType: typeof(byte[]),
                oldType: "bytea");

            migrationBuilder.AddColumn<int>(
                name: "Points",
                table: "employee_salaries",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<byte[]>(
                name: "EncryptedSalaryPerPoint",
                table: "employee_salaries",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.Sql(
                """
                UPDATE employee_salaries
                SET "Points" = 1, "EncryptedSalaryPerPoint" = "EncryptedSalary";
                """);
        }
    }
}
