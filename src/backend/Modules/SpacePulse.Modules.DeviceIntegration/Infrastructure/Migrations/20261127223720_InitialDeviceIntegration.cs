using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SpacePulse.Modules.DeviceIntegration.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialDeviceIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "device_devices",
                columns: table => new
                {
                    DeviceId = table.Column<string>(type: "TEXT", maxLength: 48, nullable: false),
                    RoomId = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    EvidenceClass = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Active = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_device_devices", x => x.DeviceId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_device_devices_RoomId",
                table: "device_devices",
                column: "RoomId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "device_devices");
        }
    }
}
