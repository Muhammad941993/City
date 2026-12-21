using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityGuide.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PropertyKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "Properties",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Properties");
        }
    }
}
