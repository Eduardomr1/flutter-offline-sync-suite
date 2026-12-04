using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FieldSync.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSyncConflicts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SyncConflicts",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeviceId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ClientPayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ServerSnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConflictReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ResolutionNotes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    DetectedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedBy = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncConflicts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SyncConflicts_FieldWorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalSchema: "sync",
                        principalTable: "FieldWorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_DeviceId_DetectedAtUtc",
                schema: "sync",
                table: "SyncConflicts",
                columns: new[] { "DeviceId", "DetectedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_Status_DetectedAtUtc",
                schema: "sync",
                table: "SyncConflicts",
                columns: new[] { "Status", "DetectedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_WorkOrderId_DetectedAtUtc",
                schema: "sync",
                table: "SyncConflicts",
                columns: new[] { "WorkOrderId", "DetectedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SyncConflicts",
                schema: "sync");
        }
    }
}
