using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIService.Migrations
{
    /// <inheritdoc />
    public partial class InitialAiUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_usages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeviceId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Feature = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreditsUsed = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_usages", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_usages_CreatedAt",
                table: "ai_usages",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ai_usages_DeviceId",
                table: "ai_usages",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_usages_UserId",
                table: "ai_usages",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_usages");
        }
    }
}
