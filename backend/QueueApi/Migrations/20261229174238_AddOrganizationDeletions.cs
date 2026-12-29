using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QueueApi.Migrations
{
    /// <inheritdoc />
    public partial class AddOrganizationDeletions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "organization_deletions",
                schema: "queue",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organization_deletions", x => x.OrganizationId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_organization_deletions_RequestedAt",
                schema: "queue",
                table: "organization_deletions",
                column: "RequestedAt",
                filter: "\"CompletedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "organization_deletions",
                schema: "queue");
        }
    }
}
