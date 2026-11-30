using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trailink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDestinationLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 只加两列，不改已有数据。
            migrationBuilder.AddColumn<decimal>(
                name: "latitude",
                table: "destinations",
                type: "numeric(8,5)",
                precision: 8,
                scale: 5,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "longitude",
                table: "destinations",
                type: "numeric(8,5)",
                precision: 8,
                scale: 5,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "latitude",
                table: "destinations");

            migrationBuilder.DropColumn(
                name: "longitude",
                table: "destinations");
        }
    }
}
