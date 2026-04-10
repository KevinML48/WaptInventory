using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Services;
using WaptInventory.Infrastructure.Data;

namespace WaptInventory.Infrastructure.Services;

public sealed class DatabaseInitializer : IDatabaseInitializer
{
    private const string InitialMigrationId = "20260402180000_InitialCreate";
    private const string EfCoreProductVersion = "8.0.0";

    private static readonly string[] ApplicationTableNames =
    [
        "AppSettings",
        "Machines",
        "Packages",
        "MachinePackages",
        "SyncHistories",
    ];

    private static readonly string[] LegacySchemaBootstrapCommands =
    [
        """
        CREATE TABLE IF NOT EXISTS \"AppSettings\" (
            \"Id\" TEXT NOT NULL CONSTRAINT \"PK_AppSettings\" PRIMARY KEY,
            \"Key\" TEXT NOT NULL,
            \"Value\" TEXT NULL,
            \"UpdatedAtUtc\" TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS \"Machines\" (
            \"Id\" TEXT NOT NULL CONSTRAINT \"PK_Machines\" PRIMARY KEY,
            \"Hostname\" TEXT NOT NULL,
            \"FullyQualifiedDomainName\" TEXT NULL,
            \"WaptHostId\" TEXT NULL,
            \"OperatingSystem\" TEXT NULL,
            \"IpAddress\" TEXT NULL,
            \"LastSeenAtUtc\" TEXT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS \"Packages\" (
            \"Id\" TEXT NOT NULL CONSTRAINT \"PK_Packages\" PRIMARY KEY,
            \"Identifier\" TEXT NOT NULL,
            \"DisplayName\" TEXT NULL,
            \"RepositoryVersion\" TEXT NULL,
            \"Description\" TEXT NULL,
            \"LastSeenAtUtc\" TEXT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS \"SyncHistories\" (
            \"Id\" TEXT NOT NULL CONSTRAINT \"PK_SyncHistories\" PRIMARY KEY,
            \"StartedAtUtc\" TEXT NOT NULL,
            \"CompletedAtUtc\" TEXT NULL,
            \"Status\" TEXT NOT NULL,
            \"MachinesProcessedCount\" INTEGER NOT NULL,
            \"PackagesProcessedCount\" INTEGER NOT NULL,
            \"IgnoredElementsCount\" INTEGER NOT NULL DEFAULT 0,
            \"AnomaliesCount\" INTEGER NOT NULL DEFAULT 0,
            \"ErrorMessage\" TEXT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS \"MachinePackages\" (
            \"MachineId\" TEXT NOT NULL,
            \"PackageId\" TEXT NOT NULL,
            \"InstalledVersion\" TEXT NOT NULL,
            \"LastReportedAtUtc\" TEXT NOT NULL,
            CONSTRAINT \"PK_MachinePackages\" PRIMARY KEY (\"MachineId\", \"PackageId\"),
            CONSTRAINT \"FK_MachinePackages_Machines_MachineId\" FOREIGN KEY (\"MachineId\") REFERENCES \"Machines\" (\"Id\") ON DELETE CASCADE,
            CONSTRAINT \"FK_MachinePackages_Packages_PackageId\" FOREIGN KEY (\"PackageId\") REFERENCES \"Packages\" (\"Id\") ON DELETE CASCADE
        );
        """,
        "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AppSettings_Key\" ON \"AppSettings\" (\"Key\");",
        "CREATE INDEX IF NOT EXISTS \"IX_Machines_Hostname\" ON \"Machines\" (\"Hostname\");",
        "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Machines_WaptHostId\" ON \"Machines\" (\"WaptHostId\");",
        "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Packages_Identifier\" ON \"Packages\" (\"Identifier\");",
        "CREATE INDEX IF NOT EXISTS \"IX_SyncHistories_StartedAtUtc\" ON \"SyncHistories\" (\"StartedAtUtc\");",
        "CREATE INDEX IF NOT EXISTS \"IX_MachinePackages_LastReportedAtUtc\" ON \"MachinePackages\" (\"LastReportedAtUtc\");",
        "CREATE INDEX IF NOT EXISTS \"IX_MachinePackages_PackageId\" ON \"MachinePackages\" (\"PackageId\");",
    ];

    private readonly SqliteAppDbContextFactory _dbContextFactory;

    public DatabaseInitializer(SqliteAppDbContextFactory dbContextFactory)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        if (await RequiresLegacyBaselineAsync(dbContext, cancellationToken))
        {
            await BaselineLegacyDatabaseAsync(dbContext, cancellationToken);
        }

        await dbContext.Database.MigrateAsync(cancellationToken);
    }

    private async Task<bool> RequiresLegacyBaselineAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        if (!File.Exists(_dbContextFactory.DatabaseFilePath))
        {
            return false;
        }

        var databaseConnection = dbContext.Database.GetDbConnection();
        await databaseConnection.OpenAsync(cancellationToken);

        try
        {
            if (!await HasAnyApplicationTablesAsync(databaseConnection, cancellationToken))
            {
                return false;
            }

            return !await MigrationRecordedAsync(databaseConnection, InitialMigrationId, cancellationToken);
        }
        finally
        {
            await databaseConnection.CloseAsync();
        }
    }

    private static async Task BaselineLegacyDatabaseAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        var databaseConnection = dbContext.Database.GetDbConnection();
        await databaseConnection.OpenAsync(cancellationToken);

        try
        {
            await using var transaction = await databaseConnection.BeginTransactionAsync(cancellationToken);

            try
            {
                foreach (var commandText in LegacySchemaBootstrapCommands)
                {
                    await ExecuteNonQueryAsync(databaseConnection, transaction, commandText, cancellationToken);
                }

                await EnsureColumnExistsAsync(
                    databaseConnection,
                    transaction,
                    "Packages",
                    "RepositoryVersion",
                    "ALTER TABLE \"Packages\" ADD COLUMN \"RepositoryVersion\" TEXT NULL;",
                    cancellationToken);
                await EnsureColumnExistsAsync(
                    databaseConnection,
                    transaction,
                    "SyncHistories",
                    "IgnoredElementsCount",
                    "ALTER TABLE \"SyncHistories\" ADD COLUMN \"IgnoredElementsCount\" INTEGER NOT NULL DEFAULT 0;",
                    cancellationToken);
                await EnsureColumnExistsAsync(
                    databaseConnection,
                    transaction,
                    "SyncHistories",
                    "AnomaliesCount",
                    "ALTER TABLE \"SyncHistories\" ADD COLUMN \"AnomaliesCount\" INTEGER NOT NULL DEFAULT 0;",
                    cancellationToken);

                await ExecuteNonQueryAsync(
                    databaseConnection,
                    transaction,
                    """
                    CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (
                        \"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY,
                        \"ProductVersion\" TEXT NOT NULL
                    );
                    """,
                    cancellationToken);
                await ExecuteNonQueryAsync(
                    databaseConnection,
                    transaction,
                    $"INSERT OR IGNORE INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('{InitialMigrationId}', '{EfCoreProductVersion}');",
                    cancellationToken);

                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }
        finally
        {
            await databaseConnection.CloseAsync();
        }
    }

    private static async Task<bool> HasAnyApplicationTablesAsync(DbConnection databaseConnection, CancellationToken cancellationToken)
    {
        foreach (var tableName in ApplicationTableNames)
        {
            if (await TableExistsAsync(databaseConnection, tableName, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task EnsureColumnExistsAsync(
        DbConnection databaseConnection,
        DbTransaction transaction,
        string tableName,
        string columnName,
        string alterTableSql,
        CancellationToken cancellationToken)
    {
        if (await ColumnExistsAsync(databaseConnection, tableName, columnName, cancellationToken))
        {
            return;
        }

        await ExecuteNonQueryAsync(databaseConnection, transaction, alterTableSql, cancellationToken);
    }

    private static async Task<bool> ColumnExistsAsync(
        DbConnection databaseConnection,
        string tableName,
        string columnName,
        CancellationToken cancellationToken)
    {
        await using var command = databaseConnection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{tableName}');";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            if (reader.FieldCount > 1 && string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<bool> TableExistsAsync(
        DbConnection databaseConnection,
        string tableName,
        CancellationToken cancellationToken)
    {
        await using var command = databaseConnection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $tableName LIMIT 1;";

        var tableNameParameter = command.CreateParameter();
        tableNameParameter.ParameterName = "$tableName";
        tableNameParameter.Value = tableName;
        command.Parameters.Add(tableNameParameter);

        return await command.ExecuteScalarAsync(cancellationToken) is not null;
    }

    private static async Task<bool> MigrationRecordedAsync(
        DbConnection databaseConnection,
        string migrationId,
        CancellationToken cancellationToken)
    {
        if (!await TableExistsAsync(databaseConnection, "__EFMigrationsHistory", cancellationToken))
        {
            return false;
        }

        await using var command = databaseConnection.CreateCommand();
        command.CommandText = "SELECT 1 FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = $migrationId LIMIT 1;";

        var migrationIdParameter = command.CreateParameter();
        migrationIdParameter.ParameterName = "$migrationId";
        migrationIdParameter.Value = migrationId;
        command.Parameters.Add(migrationIdParameter);

        return await command.ExecuteScalarAsync(cancellationToken) is not null;
    }

    private static async Task ExecuteNonQueryAsync(
        DbConnection databaseConnection,
        DbTransaction transaction,
        string commandText,
        CancellationToken cancellationToken)
    {
        await using var command = databaseConnection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = commandText;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}