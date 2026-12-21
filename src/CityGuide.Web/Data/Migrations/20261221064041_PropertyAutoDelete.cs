using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityGuide.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PropertyAutoDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoDelete",
                table: "Properties",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutoDelete",
                table: "Properties");
        }
    }
}
