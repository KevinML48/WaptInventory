using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Models;

namespace WaptInventory.Infrastructure.Data;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    public DbSet<Machine> Machines => Set<Machine>();

    public DbSet<MachinePackage> MachinePackages => Set<MachinePackage>();

    public DbSet<Package> Packages => Set<Package>();

    public DbSet<SyncHistory> SyncHistories => Set<SyncHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}