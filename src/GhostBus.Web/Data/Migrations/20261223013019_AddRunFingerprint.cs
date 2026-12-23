using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhostBus.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRunFingerprint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Fingerprint",
                table: "Runs",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Fingerprint",
                table: "Runs");
        }
    }
}
