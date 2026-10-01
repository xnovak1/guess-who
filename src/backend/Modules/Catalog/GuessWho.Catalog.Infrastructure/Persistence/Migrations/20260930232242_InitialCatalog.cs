using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "persons",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    aliases = table.Column<string[]>(type: "text[]", nullable: false),
                    knowledge_object_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    knowledge_revision_id = table.Column<long>(type: "bigint", nullable: true),
                    knowledge_length = table.Column<int>(type: "integer", nullable: true),
                    knowledge_fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    image_object_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    image_content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    wikipedia_language = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wikipedia_title = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_persons", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "daily_puzzles",
                schema: "catalog",
                columns: table => new
                {
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_puzzles", x => x.date);
                    table.ForeignKey(
                        name: "fk_daily_puzzles_persons_person_id",
                        column: x => x.person_id,
                        principalSchema: "catalog",
                        principalTable: "persons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_daily_puzzles_person_id",
                schema: "catalog",
                table: "daily_puzzles",
                column: "person_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "daily_puzzles",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "persons",
                schema: "catalog");
        }
    }
}
