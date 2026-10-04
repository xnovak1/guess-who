using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuessWho.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "summary_created_at",
                schema: "catalog",
                table: "persons",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "summary_length",
                schema: "catalog",
                table: "persons",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "summary_object_key",
                schema: "catalog",
                table: "persons",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "summary_revision_id",
                schema: "catalog",
                table: "persons",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "summary_created_at",
                schema: "catalog",
                table: "persons");

            migrationBuilder.DropColumn(
                name: "summary_length",
                schema: "catalog",
                table: "persons");

            migrationBuilder.DropColumn(
                name: "summary_object_key",
                schema: "catalog",
                table: "persons");

            migrationBuilder.DropColumn(
                name: "summary_revision_id",
                schema: "catalog",
                table: "persons");
        }
    }
}
