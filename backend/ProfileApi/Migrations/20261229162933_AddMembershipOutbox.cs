using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProfileApi.Migrations
{
    /// <inheritdoc />
    public partial class AddMembershipOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "membership_outbox_events",
                schema: "profile",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LastError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_membership_outbox_events", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_membership_outbox_events_NextAttemptAt_OccurredAt",
                schema: "profile",
                table: "membership_outbox_events",
                columns: new[] { "NextAttemptAt", "OccurredAt" },
                filter: "\"ProcessedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "membership_outbox_events",
                schema: "profile");
        }
    }
}
