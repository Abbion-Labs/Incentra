using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VariableCompensation.Infrastructure.Migrations
{
    /// <summary>
    /// Data only. An evaluation returned for revision used to go back to Draft and was told apart from other drafts by
    /// its controller comment. It has a status of its own now: Returned. The status history is renamed the same way,
    /// so a return and the next sending read as such, whenever they happened.
    /// </summary>
    public partial class MarkReturnedEvaluations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE evaluations
                SET "Status" = 'Returned'
                WHERE "Status" = 'Draft'
                  AND "ControllerComment" IS NOT NULL
                  AND btrim("ControllerComment") <> '';

                UPDATE evaluation_status_history
                SET "ToStatus" = 'Returned'
                WHERE "ToStatus" = 'Draft'
                  AND "FromStatus" IN ('Submitted', 'UnderReview');

                UPDATE evaluation_status_history AS h
                SET "FromStatus" = 'Returned'
                WHERE h."FromStatus" = 'Draft'
                  AND (
                      SELECT p."ToStatus"
                      FROM evaluation_status_history AS p
                      WHERE p."EvaluationId" = h."EvaluationId"
                        AND (p."ChangedAt", p."Id") < (h."ChangedAt", h."Id")
                      ORDER BY p."ChangedAt" DESC, p."Id" DESC
                      LIMIT 1) = 'Returned';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A returned evaluation keeps its controller comment, which is how the earlier code recognizes it.
            migrationBuilder.Sql(
                """
                UPDATE evaluation_status_history SET "FromStatus" = 'Draft' WHERE "FromStatus" = 'Returned';
                UPDATE evaluation_status_history SET "ToStatus" = 'Draft' WHERE "ToStatus" = 'Returned';
                UPDATE evaluations SET "Status" = 'Draft' WHERE "Status" = 'Returned';
                """);
        }
    }
}
