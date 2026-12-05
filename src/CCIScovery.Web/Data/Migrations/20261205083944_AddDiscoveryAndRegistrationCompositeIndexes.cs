using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CCIScovery.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDiscoveryAndRegistrationCompositeIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Registrations_EventId",
                table: "Registrations");

            migrationBuilder.CreateIndex(
                name: "IX_Registrations_EventId_Status",
                table: "Registrations",
                columns: new[] { "EventId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_Status_EndDateUtc_StartDateUtc",
                table: "Events",
                columns: new[] { "Status", "EndDateUtc", "StartDateUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Registrations_EventId_Status",
                table: "Registrations");

            migrationBuilder.DropIndex(
                name: "IX_Events_Status_EndDateUtc_StartDateUtc",
                table: "Events");

            migrationBuilder.CreateIndex(
                name: "IX_Registrations_EventId",
                table: "Registrations",
                column: "EventId");
        }
    }
}
