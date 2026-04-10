using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Settings;

namespace WaptInventory.Infrastructure.Data;

public sealed class SqliteAppDbContextFactory
{
    private readonly DatabaseSettings _databaseSettings;

    public SqliteAppDbContextFactory(DatabaseSettings databaseSettings)
    {
        _databaseSettings = databaseSettings ?? throw new ArgumentNullException(nameof(databaseSettings));
    }

    public string DatabaseFilePath => _databaseSettings.GetDatabaseFilePath();

    public AppDbContext CreateDbContext()
    {
        var databaseDirectoryPath = Path.GetDirectoryName(DatabaseFilePath);

        if (string.IsNullOrWhiteSpace(databaseDirectoryPath))
        {
            throw new InvalidOperationException("Unable to resolve the SQLite database directory path.");
        }

        Directory.CreateDirectory(databaseDirectoryPath);

        var dbContextOptionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        dbContextOptionsBuilder.UseSqlite($"Data Source={DatabaseFilePath}");

        return new AppDbContext(dbContextOptionsBuilder.Options);
    }
}