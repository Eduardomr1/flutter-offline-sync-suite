using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FieldSync.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttachmentsAndDevices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeviceProfiles",
                schema: "sync",
                columns: table => new
                {
                    DeviceId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Platform = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AppVersion = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    PendingOutboxCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    TotalSyncedMutations = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    BatteryPercent = table.Column<int>(type: "int", nullable: true),
                    LastHeartbeatAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceProfiles", x => x.DeviceId);
                });

            migrationBuilder.CreateTable(
                name: "OrderAttachments",
                schema: "sync",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClientAttachmentId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256Checksum = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StorageUri = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DeviceId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CapturedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderAttachments_FieldWorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalSchema: "sync",
                        principalTable: "FieldWorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceProfiles_LastHeartbeatAtUtc",
                schema: "sync",
                table: "DeviceProfiles",
                column: "LastHeartbeatAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_OrderAttachments_WorkOrderId_CapturedAtUtc",
                schema: "sync",
                table: "OrderAttachments",
                columns: new[] { "WorkOrderId", "CapturedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_OrderAttachments_ClientAttachmentId",
                schema: "sync",
                table: "OrderAttachments",
                column: "ClientAttachmentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeviceProfiles",
                schema: "sync");

            migrationBuilder.DropTable(
                name: "OrderAttachments",
                schema: "sync");
        }
    }
}
