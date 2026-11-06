using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityGuide.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaceImportBatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ImportBatchId",
                table: "Places",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Places_ImportBatchId",
                table: "Places",
                column: "ImportBatchId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Places_ImportBatchId",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "ImportBatchId",
                table: "Places");
        }
    }
}
