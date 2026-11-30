using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MorWalPizVideo.ShootingRange.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261127230213_AddShootingRangePunchCards : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "card_sizes",
            table: "shooting_range_configs",
            type: "nvarchar(max)",
            nullable: false,
            defaultValueSql: "N'[]'");

        migrationBuilder.AddColumn<bool>(
            name: "card_coverage_known",
            table: "shooting_range_bookings",
            type: "bit",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "card_entrance_returned",
            table: "shooting_range_bookings",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddUniqueConstraint(
            name: "AK_shooting_range_bookings_tenant_id_id_user_id",
            table: "shooting_range_bookings",
            columns: new[] { "tenant_id", "id", "user_id" });

        migrationBuilder.CreateTable(
            name: "shooting_range_card_requests",
            columns: table => new
            {
                id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                user_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                entrances = table.Column<int>(type: "int", nullable: false),
                status = table.Column<int>(type: "int", nullable: false),
                tenant_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                creation_date_time = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_shooting_range_card_requests", x => x.id);
                table.UniqueConstraint("AK_shooting_range_card_requests_tenant_id_id_user_id", x => new { x.tenant_id, x.id, x.user_id });
                table.CheckConstraint("ck_range_card_request_entrances", "[entrances] > 0");
                table.CheckConstraint("ck_range_card_request_status", "[status] IN (0, 1, 2)");
                table.ForeignKey(
                    name: "FK_shooting_range_card_requests_shooting_range_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "shooting_range_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_shooting_range_card_requests_shooting_range_users_tenant_id_user_id",
                    columns: x => new { x.tenant_id, x.user_id },
                    principalTable: "shooting_range_users",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "shooting_range_cards",
            columns: table => new
            {
                id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                user_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                entrances = table.Column<int>(type: "int", nullable: false),
                is_paid = table.Column<bool>(type: "bit", nullable: false),
                issued_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                request_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                tenant_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                creation_date_time = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_shooting_range_cards", x => x.id);
                table.UniqueConstraint("AK_shooting_range_cards_tenant_id_id_user_id", x => new { x.tenant_id, x.id, x.user_id });
                table.CheckConstraint("ck_range_card_entrances", "[entrances] > 0");
                table.ForeignKey(
                    name: "FK_shooting_range_cards_shooting_range_card_requests_tenant_id_request_id_user_id",
                    columns: x => new { x.tenant_id, x.request_id, x.user_id },
                    principalTable: "shooting_range_card_requests",
                    principalColumns: new[] { "tenant_id", "id", "user_id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_shooting_range_cards_shooting_range_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "shooting_range_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_shooting_range_cards_shooting_range_users_tenant_id_user_id",
                    columns: x => new { x.tenant_id, x.user_id },
                    principalTable: "shooting_range_users",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "shooting_range_card_usages",
            columns: table => new
            {
                id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                user_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                card_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                booking_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                tenant_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                creation_date_time = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_shooting_range_card_usages", x => x.id);
                table.ForeignKey(
                    name: "FK_shooting_range_card_usages_shooting_range_bookings_tenant_id_booking_id_user_id",
                    columns: x => new { x.tenant_id, x.booking_id, x.user_id },
                    principalTable: "shooting_range_bookings",
                    principalColumns: new[] { "tenant_id", "id", "user_id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_shooting_range_card_usages_shooting_range_cards_tenant_id_card_id_user_id",
                    columns: x => new { x.tenant_id, x.card_id, x.user_id },
                    principalTable: "shooting_range_cards",
                    principalColumns: new[] { "tenant_id", "id", "user_id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_shooting_range_card_usages_shooting_range_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "shooting_range_tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ux_range_card_request_pending",
            table: "shooting_range_card_requests",
            columns: new[] { "tenant_id", "user_id" },
            unique: true,
            filter: "[status] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_shooting_range_card_usages_tenant_id_booking_id",
            table: "shooting_range_card_usages",
            columns: new[] { "tenant_id", "booking_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_shooting_range_card_usages_tenant_id_booking_id_user_id",
            table: "shooting_range_card_usages",
            columns: new[] { "tenant_id", "booking_id", "user_id" });

        migrationBuilder.CreateIndex(
            name: "IX_shooting_range_card_usages_tenant_id_card_id",
            table: "shooting_range_card_usages",
            columns: new[] { "tenant_id", "card_id" });

        migrationBuilder.CreateIndex(
            name: "IX_shooting_range_card_usages_tenant_id_card_id_user_id",
            table: "shooting_range_card_usages",
            columns: new[] { "tenant_id", "card_id", "user_id" });

        migrationBuilder.CreateIndex(
            name: "IX_shooting_range_cards_tenant_id_request_id",
            table: "shooting_range_cards",
            columns: new[] { "tenant_id", "request_id" },
            unique: true,
            filter: "[request_id] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_shooting_range_cards_tenant_id_request_id_user_id",
            table: "shooting_range_cards",
            columns: new[] { "tenant_id", "request_id", "user_id" });

        migrationBuilder.CreateIndex(
            name: "IX_shooting_range_cards_tenant_id_user_id_issued_utc",
            table: "shooting_range_cards",
            columns: new[] { "tenant_id", "user_id", "issued_utc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "shooting_range_card_usages");

        migrationBuilder.DropTable(
            name: "shooting_range_cards");

        migrationBuilder.DropTable(
            name: "shooting_range_card_requests");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_shooting_range_bookings_tenant_id_id_user_id",
            table: "shooting_range_bookings");

        migrationBuilder.DropColumn(
            name: "card_sizes",
            table: "shooting_range_configs");

        migrationBuilder.DropColumn(
            name: "card_coverage_known",
            table: "shooting_range_bookings");

        migrationBuilder.DropColumn(
            name: "card_entrance_returned",
            table: "shooting_range_bookings");
    }
}
