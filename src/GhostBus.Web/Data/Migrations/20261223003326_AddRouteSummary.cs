using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhostBus.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRouteSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StartsAt",
                table: "TripStatuses",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.CreateTable(
                name: "DailyRouteSummaries",
                columns: table => new
                {
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    RouteId = table.Column<string>(type: "text", nullable: false),
                    RouteName = table.Column<string>(type: "text", nullable: false),
                    Updates = table.Column<int>(type: "integer", nullable: false),
                    OnTimeUpdates = table.Column<int>(type: "integer", nullable: false),
                    Ghosts = table.Column<int>(type: "integer", nullable: false),
                    UnclearTrips = table.Column<int>(type: "integer", nullable: false),
                    FirstQuarter = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MedianDelays = table.Column<int?[]>(type: "integer[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyRouteSummaries", x => new { x.RunId, x.RouteId });
                    table.ForeignKey(
                        name: "FK_DailyRouteSummaries_Runs_RunId",
                        column: x => x.RunId,
                        principalTable: "Runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DailyRouteSummaries");

            migrationBuilder.DropColumn(
                name: "StartsAt",
                table: "TripStatuses");
        }
    }
}
