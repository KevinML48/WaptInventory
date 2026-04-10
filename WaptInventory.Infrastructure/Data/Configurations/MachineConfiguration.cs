using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaptInventory.Core.Models;

namespace WaptInventory.Infrastructure.Data.Configurations;

public sealed class MachineConfiguration : IEntityTypeConfiguration<Machine>
{
    public void Configure(EntityTypeBuilder<Machine> builder)
    {
        builder.ToTable("Machines");

        builder.HasKey(machine => machine.Id);

        builder.Property(machine => machine.Hostname)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(machine => machine.FullyQualifiedDomainName)
            .HasMaxLength(255);

        builder.Property(machine => machine.WaptHostId)
            .HasMaxLength(128);

        builder.Property(machine => machine.OperatingSystem)
            .HasMaxLength(255);

        builder.Property(machine => machine.IpAddress)
            .HasMaxLength(64);

        builder.Property(machine => machine.Site)
            .HasMaxLength(255);

        builder.Property(machine => machine.OrganizationalUnit)
            .HasMaxLength(1024);

        builder.Property(machine => machine.DirectoryDistinguishedName)
            .HasMaxLength(2048);

        builder.Property(machine => machine.Status)
            .HasMaxLength(128);

        builder.Property(machine => machine.LastSeenAtUtc);

        builder.HasIndex(machine => machine.Hostname);
        builder.HasIndex(machine => machine.OrganizationalUnit);
        builder.HasIndex(machine => machine.LastSeenAtUtc);
        builder.HasIndex(machine => machine.Status);
        builder.HasIndex(machine => machine.WaptHostId)
            .IsUnique();
    }
}