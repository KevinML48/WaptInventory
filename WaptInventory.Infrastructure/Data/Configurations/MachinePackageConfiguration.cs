using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaptInventory.Core.Models;

namespace WaptInventory.Infrastructure.Data.Configurations;

public sealed class MachinePackageConfiguration : IEntityTypeConfiguration<MachinePackage>
{
    public void Configure(EntityTypeBuilder<MachinePackage> builder)
    {
        builder.ToTable("MachinePackages");

        builder.HasKey(machinePackage => new { machinePackage.MachineId, machinePackage.PackageId });

        builder.Property(machinePackage => machinePackage.InstalledVersion)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(machinePackage => machinePackage.LastReportedAtUtc)
            .IsRequired();

        builder.HasOne(machinePackage => machinePackage.Machine)
            .WithMany(machine => machine.MachinePackages)
            .HasForeignKey(machinePackage => machinePackage.MachineId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(machinePackage => machinePackage.Package)
            .WithMany(package => package.MachinePackages)
            .HasForeignKey(machinePackage => machinePackage.PackageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(machinePackage => machinePackage.PackageId);
        builder.HasIndex(machinePackage => machinePackage.LastReportedAtUtc);
    }
}