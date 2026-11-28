using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FieldSync.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sync");

            migrationBuilder.CreateTable(
                name: "FieldWorkOrders",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CustomerName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    SiteAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    TechnicianName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Priority = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false, defaultValue: ""),
                    ChecklistJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValue: "[]"),
                    Latitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    Longitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ClientMutationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FieldWorkOrders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SyncMutationAudits",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeviceId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ClientMutationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Operation = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ConflictStrategy = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    ServerVersion = table.Column<long>(type: "bigint", nullable: false),
                    ConflictDetails = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncMutationAudits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FieldWorkOrders_DeletedAtUtc",
                schema: "sync",
                table: "FieldWorkOrders",
                column: "DeletedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_FieldWorkOrders_DeltaSync",
                schema: "sync",
                table: "FieldWorkOrders",
                columns: new[] { "UpdatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_FieldWorkOrders_OrderCode",
                schema: "sync",
                table: "FieldWorkOrders",
                column: "OrderCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyncMutationAudits_DeviceId_ProcessedAtUtc",
                schema: "sync",
                table: "SyncMutationAudits",
                columns: new[] { "DeviceId", "ProcessedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_SyncMutationAudits_ClientMutationId",
                schema: "sync",
                table: "SyncMutationAudits",
                column: "ClientMutationId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FieldWorkOrders",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "SyncMutationAudits",
                schema: "sync");
        }
    }
}
