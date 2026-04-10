using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaptInventory.Core.Models;

namespace WaptInventory.Infrastructure.Data.Configurations;

public sealed class AppSettingConfiguration : IEntityTypeConfiguration<AppSetting>
{
    public void Configure(EntityTypeBuilder<AppSetting> builder)
    {
        builder.ToTable("AppSettings");

        builder.HasKey(setting => setting.Id);

        builder.Property(setting => setting.Key)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(setting => setting.Value)
            .HasMaxLength(4000);

        builder.Property(setting => setting.UpdatedAtUtc)
            .IsRequired();

        builder.HasIndex(setting => setting.Key)
            .IsUnique();
    }
}