using Microsoft.EntityFrameworkCore.Design;
using WaptInventory.Core.Settings;

namespace WaptInventory.Infrastructure.Data;

public sealed class AppDbContextDesignFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var databaseSettings = new DatabaseSettings();
        var dbContextFactory = new SqliteAppDbContextFactory(databaseSettings);

        return dbContextFactory.CreateDbContext();
    }
}