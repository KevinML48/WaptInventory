using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaptInventory.Core.Models;

namespace WaptInventory.Infrastructure.Data.Configurations;

public sealed class PackageConfiguration : IEntityTypeConfiguration<Package>
{
    public void Configure(EntityTypeBuilder<Package> builder)
    {
        builder.ToTable("Packages");

        builder.HasKey(package => package.Id);

        builder.Property(package => package.Identifier)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(package => package.DisplayName)
            .HasMaxLength(255);

        builder.Property(package => package.RepositoryVersion)
            .HasMaxLength(128);

        builder.Property(package => package.Description)
            .HasMaxLength(2000);

        builder.Property(package => package.LastSeenAtUtc);

        builder.HasIndex(package => package.Identifier)
            .IsUnique();
    }
}