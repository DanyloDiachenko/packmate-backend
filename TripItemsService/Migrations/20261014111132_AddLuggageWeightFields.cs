using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TripItemsService.Migrations
{
    /// <inheritdoc />
    public partial class AddLuggageWeightFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EstimatedWeightGrams",
                table: "trip_items",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LuggageId",
                table: "trip_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "WeightConfidence",
                table: "trip_items",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WeightGrams",
                table: "trip_items",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WeightSource",
                table: "trip_items",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.CreateIndex(
                name: "IX_trip_items_LuggageId",
                table: "trip_items",
                column: "LuggageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_trip_items_LuggageId",
                table: "trip_items");

            migrationBuilder.DropColumn(
                name: "EstimatedWeightGrams",
                table: "trip_items");

            migrationBuilder.DropColumn(
                name: "LuggageId",
                table: "trip_items");

            migrationBuilder.DropColumn(
                name: "WeightConfidence",
                table: "trip_items");

            migrationBuilder.DropColumn(
                name: "WeightGrams",
                table: "trip_items");

            migrationBuilder.DropColumn(
                name: "WeightSource",
                table: "trip_items");
        }
    }
}
