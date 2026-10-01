using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Statistics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "statistics");

            migrationBuilder.CreateTable(
                name: "player_daily_results",
                schema: "statistics",
                columns: table => new
                {
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    solved = table.Column<bool>(type: "boolean", nullable: false),
                    question_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_daily_results", x => new { x.player_id, x.date });
                });

            migrationBuilder.CreateIndex(
                name: "ix_player_daily_results_date_solved",
                schema: "statistics",
                table: "player_daily_results",
                columns: new[] { "date", "solved" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "player_daily_results",
                schema: "statistics");
        }
    }
}
