using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using WaptInventory.Core.Models;

#nullable disable

namespace WaptInventory.Infrastructure.Data.Migrations;

[DbContext(typeof(AppDbContext))]
public partial class AppDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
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

            b.Property<string>(machine => machine.DirectoryDistinguishedName)
                .HasMaxLength(2048)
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

            b.Property<string>(machine => machine.OrganizationalUnit)
                .HasMaxLength(1024)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.OperatingSystem)
                .HasMaxLength(255)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.Site)
                .HasMaxLength(255)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.Status)
                .HasMaxLength(128)
                .HasColumnType("TEXT");

            b.Property<string>(machine => machine.WaptHostId)
                .HasMaxLength(128)
                .HasColumnType("TEXT");

            b.HasKey(machine => machine.Id);

            b.HasIndex(machine => machine.Hostname);

            b.HasIndex(machine => machine.LastSeenAtUtc);

            b.HasIndex(machine => machine.OrganizationalUnit);

            b.HasIndex(machine => machine.Status);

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