using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VariableCompensation.Infrastructure.Migrations
{
    /// <summary>
    /// Room for the one salary that takes the place of points and pay per point. <c>EmployeeSalaryConversion</c> fills
    /// it between this migration and <see cref="ReplacePointsWithSalary"/>, since only the application can decrypt.
    /// </summary>
    public partial class AddEncryptedSalary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "EncryptedSalary",
                table: "employee_salaries",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EncryptedSalary",
                table: "employee_salaries");
        }
    }
}
