using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WaptInventory.Core.Models;

#nullable disable

namespace WaptInventory.Infrastructure.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20260402180000_InitialCreate")]
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AppSettings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Key = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Value = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppSettings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Machines",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Hostname = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                FullyQualifiedDomainName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: true),
                WaptHostId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                OperatingSystem = table.Column<string>(type: "TEXT", maxLength: 255, nullable: true),
                IpAddress = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                LastSeenAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Machines", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Packages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Identifier = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                DisplayName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: true),
                RepositoryVersion = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                LastSeenAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Packages", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SyncHistories",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                StartedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                CompletedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                MachinesProcessedCount = table.Column<int>(type: "INTEGER", nullable: false),
                PackagesProcessedCount = table.Column<int>(type: "INTEGER", nullable: false),
                IgnoredElementsCount = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                AnomaliesCount = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SyncHistories", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "MachinePackages",
            columns: table => new
            {
                MachineId = table.Column<Guid>(type: "TEXT", nullable: false),
                PackageId = table.Column<Guid>(type: "TEXT", nullable: false),
                InstalledVersion = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                LastReportedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MachinePackages", x => new { x.MachineId, x.PackageId });
                table.ForeignKey(
                    name: "FK_MachinePackages_Machines_MachineId",
                    column: x => x.MachineId,
                    principalTable: "Machines",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MachinePackages_Packages_PackageId",
                    column: x => x.PackageId,
                    principalTable: "Packages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AppSettings_Key",
            table: "AppSettings",
            column: "Key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Machines_Hostname",
            table: "Machines",
            column: "Hostname");

        migrationBuilder.CreateIndex(
            name: "IX_Machines_WaptHostId",
            table: "Machines",
            column: "WaptHostId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MachinePackages_LastReportedAtUtc",
            table: "MachinePackages",
            column: "LastReportedAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_MachinePackages_PackageId",
            table: "MachinePackages",
            column: "PackageId");

        migrationBuilder.CreateIndex(
            name: "IX_Packages_Identifier",
            table: "Packages",
            column: "Identifier",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SyncHistories_StartedAtUtc",
            table: "SyncHistories",
            column: "StartedAtUtc");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AppSettings");

        migrationBuilder.DropTable(
            name: "MachinePackages");

        migrationBuilder.DropTable(
            name: "SyncHistories");

        migrationBuilder.DropTable(
            name: "Machines");

        migrationBuilder.DropTable(
            name: "Packages");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder.HasAnnotation("ProductVersion", "8.0.0");
        modelBuilder.HasAnnotation("Relational:MaxIdentifierLength", 64);

        modelBuilder.Entity<AppSetting>(b =>
        {
            b.Property<Guid>(setting => setting.Id)
                .HasColumnType("TEXT");

            b.Property<string>(setting => setting.Key)
                .IsRequired()
                .HasMaxLength(200)
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset>(setting => setting.UpdatedAtUtc)
                .HasColumnType("TEXT");

            b.Property<string>(setting => setting.Value)
                .HasMaxLength(4000)
                .HasColumnType("TEXT");

            b.HasKey(setting => setting.Id);

            b.HasIndex(setting => setting.Key)
                .IsUnique();

            b.ToTable("AppSettings");
        });

        modelBuilder.Entity<Machine>(b =>
        {
            b.Property<Guid>(machine => machine.Id)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.FullyQualifiedDomainName)
                .HasMaxLength(255)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.Hostname)
                .IsRequired()
                .HasMaxLength(255)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.IpAddress)
                .HasMaxLength(64)
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset?>(machine => machine.LastSeenAtUtc)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.OperatingSystem)
                .HasMaxLength(255)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.WaptHostId)
                .HasMaxLength(128)
                .HasColumnType("TEXT");

            b.HasKey(machine => machine.Id);

            b.HasIndex(machine => machine.Hostname);

            b.HasIndex(machine => machine.WaptHostId)
                .IsUnique();

            b.ToTable("Machines");
        });

        modelBuilder.Entity<Package>(b =>
        {
            b.Property<Guid>(package => package.Id)
                .HasColumnType("TEXT");

            b.Property<string>(package => package.Description)
                .HasMaxLength(2000)
                .HasColumnType("TEXT");

            b.Property<string>(package => package.DisplayName)
                .HasMaxLength(255)
                .HasColumnType("TEXT");

            b.Property<string>(package => package.Identifier)
                .IsRequired()
                .HasMaxLength(255)
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset?>(package => package.LastSeenAtUtc)
                .HasColumnType("TEXT");

            b.Property<string>(package => package.RepositoryVersion)
                .HasMaxLength(128)
                .HasColumnType("TEXT");

            b.HasKey(package => package.Id);

            b.HasIndex(package => package.Identifier)
                .IsUnique();

            b.ToTable("Packages");
        });

        modelBuilder.Entity<SyncHistory>(b =>
        {
            b.Property<Guid>(syncHistory => syncHistory.Id)
                .HasColumnType("TEXT");

            b.Property<int>(syncHistory => syncHistory.AnomaliesCount)
                .ValueGeneratedOnAdd()
                .HasColumnType("INTEGER")
                .HasDefaultValue(0);

            b.Property<DateTimeOffset?>(syncHistory => syncHistory.CompletedAtUtc)
                .HasColumnType("TEXT");

            b.Property<string>(syncHistory => syncHistory.ErrorMessage)
                .HasMaxLength(4000)
                .HasColumnType("TEXT");

            b.Property<int>(syncHistory => syncHistory.IgnoredElementsCount)
                .ValueGeneratedOnAdd()
                .HasColumnType("INTEGER")
                .HasDefaultValue(0);

            b.Property<int>(syncHistory => syncHistory.MachinesProcessedCount)
                .HasColumnType("INTEGER");

            b.Property<int>(syncHistory => syncHistory.PackagesProcessedCount)
                .HasColumnType("INTEGER");

            b.Property<DateTimeOffset>(syncHistory => syncHistory.StartedAtUtc)
                .HasColumnType("TEXT");

            b.Property<string>(syncHistory => syncHistory.Status)
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("TEXT");

            b.HasKey(syncHistory => syncHistory.Id);

            b.HasIndex(syncHistory => syncHistory.StartedAtUtc);

            b.ToTable("SyncHistories");
        });

        modelBuilder.Entity<MachinePackage>(b =>
        {
            b.Property<Guid>(machinePackage => machinePackage.MachineId)
                .HasColumnType("TEXT");

            b.Property<Guid>(machinePackage => machinePackage.PackageId)
                .HasColumnType("TEXT");

            b.Property<string>(machinePackage => machinePackage.InstalledVersion)
                .IsRequired()
                .HasMaxLength(128)
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset>(machinePackage => machinePackage.LastReportedAtUtc)
                .HasColumnType("TEXT");

            b.HasKey(machinePackage => new { machinePackage.MachineId, machinePackage.PackageId });

            b.HasIndex(machinePackage => machinePackage.LastReportedAtUtc);

            b.HasIndex(machinePackage => machinePackage.PackageId);

            b.ToTable("MachinePackages");
        });

        modelBuilder.Entity<MachinePackage>(b =>
        {
            b.HasOne(machinePackage => machinePackage.Machine)
                .WithMany(machine => machine.MachinePackages)
                .HasForeignKey(machinePackage => machinePackage.MachineId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            b.HasOne(machinePackage => machinePackage.Package)
                .WithMany(package => package.MachinePackages)
                .HasForeignKey(machinePackage => machinePackage.PackageId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            b.Navigation(machinePackage => machinePackage.Machine);

            b.Navigation(machinePackage => machinePackage.Package);
        });

        modelBuilder.Entity<Machine>(b =>
        {
            b.Navigation(machine => machine.MachinePackages);
        });

        modelBuilder.Entity<Package>(b =>
        {
            b.Navigation(package => package.MachinePackages);
        });
#pragma warning restore 612, 618
    }
}