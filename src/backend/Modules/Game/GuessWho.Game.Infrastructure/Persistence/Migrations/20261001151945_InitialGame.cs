using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Game.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialGame : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "game");

            migrationBuilder.CreateTable(
                name: "game_sessions",
                schema: "game",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    puzzle_date = table.Column<DateOnly>(type: "date", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    solved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "game_questions",
                schema: "game",
                columns: table => new
                {
                    number = table.Column<int>(type: "integer", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    answer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_questions", x => new { x.session_id, x.number });
                    table.ForeignKey(
                        name: "fk_game_questions_game_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "game",
                        principalTable: "game_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_player_id_puzzle_date",
                schema: "game",
                table: "game_sessions",
                columns: new[] { "player_id", "puzzle_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_game_sessions_puzzle_date",
                schema: "game",
                table: "game_sessions",
                column: "puzzle_date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "game_questions",
                schema: "game");

            migrationBuilder.DropTable(
                name: "game_sessions",
                schema: "game");
        }
    }
}
