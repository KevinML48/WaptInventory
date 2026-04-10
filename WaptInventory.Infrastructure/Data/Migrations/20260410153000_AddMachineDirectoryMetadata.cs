using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WaptInventory.Infrastructure.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20260410153000_AddMachineDirectoryMetadata")]
public partial class AddMachineDirectoryMetadata : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DirectoryDistinguishedName",
            table: "Machines",
            type: "TEXT",
            maxLength: 2048,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "OrganizationalUnit",
            table: "Machines",
            type: "TEXT",
            maxLength: 1024,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Site",
            table: "Machines",
            type: "TEXT",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Status",
            table: "Machines",
            type: "TEXT",
            maxLength: 128,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Machines_LastSeenAtUtc",
            table: "Machines",
            column: "LastSeenAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_Machines_OrganizationalUnit",
            table: "Machines",
            column: "OrganizationalUnit");

        migrationBuilder.CreateIndex(
            name: "IX_Machines_Status",
            table: "Machines",
            column: "Status");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Machines_LastSeenAtUtc",
            table: "Machines");

        migrationBuilder.DropIndex(
            name: "IX_Machines_OrganizationalUnit",
            table: "Machines");

        migrationBuilder.DropIndex(
            name: "IX_Machines_Status",
            table: "Machines");

        migrationBuilder.DropColumn(
            name: "DirectoryDistinguishedName",
            table: "Machines");

        migrationBuilder.DropColumn(
            name: "OrganizationalUnit",
            table: "Machines");

        migrationBuilder.DropColumn(
            name: "Site",
            table: "Machines");

        migrationBuilder.DropColumn(
            name: "Status",
            table: "Machines");
    }
}