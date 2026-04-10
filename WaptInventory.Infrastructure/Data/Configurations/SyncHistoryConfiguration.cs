using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WaptInventory.Core.Models;

namespace WaptInventory.Infrastructure.Data.Configurations;

public sealed class SyncHistoryConfiguration : IEntityTypeConfiguration<SyncHistory>
{
    public void Configure(EntityTypeBuilder<SyncHistory> builder)
    {
        builder.ToTable("SyncHistories");

        builder.HasKey(syncHistory => syncHistory.Id);

        builder.Property(syncHistory => syncHistory.StartedAtUtc)
            .IsRequired();

        builder.Property(syncHistory => syncHistory.CompletedAtUtc);

        builder.Property(syncHistory => syncHistory.Status)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(syncHistory => syncHistory.IgnoredElementsCount)
            .HasDefaultValue(0);

        builder.Property(syncHistory => syncHistory.AnomaliesCount)
            .HasDefaultValue(0);

        builder.Property(syncHistory => syncHistory.ErrorMessage)
            .HasMaxLength(4000);

        builder.HasIndex(syncHistory => syncHistory.StartedAtUtc);
    }
}