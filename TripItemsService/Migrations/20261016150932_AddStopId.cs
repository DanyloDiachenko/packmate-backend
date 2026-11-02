using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TripItemsService.Migrations
{
    /// <inheritdoc />
    public partial class AddStopId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StopId",
                table: "trip_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_trip_items_StopId",
                table: "trip_items",
                column: "StopId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_trip_items_StopId",
                table: "trip_items");

            migrationBuilder.DropColumn(
                name: "StopId",
                table: "trip_items");
        }
    }
}
