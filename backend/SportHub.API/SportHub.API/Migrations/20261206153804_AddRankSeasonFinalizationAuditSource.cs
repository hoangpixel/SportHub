using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddRankSeasonFinalizationAuditSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "ActorUserId",
                table: "RankSeasonFinalizationAudits",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "RankSeasonFinalizationAudits",
                type: "varchar(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "MANUAL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FinalizeAudit_SourceActor",
                table: "RankSeasonFinalizationAudits",
                sql: "(BINARY `Source`='MANUAL' AND `ActorUserId` IS NOT NULL AND `ActorUserId`>0) OR (BINARY `Source`='SCHEDULER' AND `ActorUserId` IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Scheduler finalization audits cannot be represented by the previous schema.");
        }
    }
}
