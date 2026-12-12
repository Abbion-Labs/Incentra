using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace VariableCompensation.Infrastructure.Migrations
{
    /// <summary>
    /// The history of evaluations. The database itself refuses to change a snapshot, and to delete one unless its whole
    /// evaluation is deleted. Existing evaluations start without snapshots: the first change of each one also records
    /// what it said until then.
    /// </summary>
    public partial class AddEvaluationSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "evaluation_snapshots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EvaluationId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SavedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SavedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    Content = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evaluation_snapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_evaluation_snapshots_evaluations_EvaluationId",
                        column: x => x.EvaluationId,
                        principalTable: "evaluations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_snapshots_EvaluationId_SavedAt",
                table: "evaluation_snapshots",
                columns: new[] { "EvaluationId", "SavedAt" });

            // A delete that comes with the evaluation runs inside the trigger of the foreign key, one level deeper.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION evaluation_snapshots_are_read_only() RETURNS trigger AS $$
                BEGIN
                    IF TG_OP = 'DELETE' AND pg_trigger_depth() > 1 THEN
                        RETURN OLD;
                    END IF;
                    RAISE EXCEPTION 'evaluation_snapshots is a history: rows are only added';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER evaluation_snapshots_read_only
                BEFORE UPDATE OR DELETE ON evaluation_snapshots
                FOR EACH ROW EXECUTE FUNCTION evaluation_snapshots_are_read_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "evaluation_snapshots");

            migrationBuilder.Sql("DROP FUNCTION evaluation_snapshots_are_read_only();");
        }
    }
}
