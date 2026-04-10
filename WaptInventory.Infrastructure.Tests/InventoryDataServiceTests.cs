using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Models;
using WaptInventory.Core.Settings;
using WaptInventory.Infrastructure.Data;
using WaptInventory.Infrastructure.Services;
using Xunit;

namespace WaptInventory.Infrastructure.Tests;

public sealed class InventoryDataServiceTests
{
    [Fact]
    public async Task GetSyncHistoriesAsync_ReturnsRowsSortedWithoutSqliteDateTimeOffsetOrdering()
    {
        await using var testScope = await InventoryDataServiceTestScope.CreateAsync();

        await using (var dbContext = testScope.DbContextFactory.CreateDbContext())
        {
            dbContext.SyncHistories.AddRange(
                new SyncHistory
                {
                    Status = "Success",
                    StartedAtUtc = DateTimeOffset.Parse("2026-04-03T08:00:00Z"),
                    CompletedAtUtc = DateTimeOffset.Parse("2026-04-03T08:05:00Z"),
                },
                new SyncHistory
                {
                    Status = "Warning",
                    StartedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
                    CompletedAtUtc = DateTimeOffset.Parse("2026-04-03T10:07:00Z"),
                });

            await dbContext.SaveChangesAsync();
        }

        var syncHistories = await testScope.Service.GetSyncHistoriesAsync();

        Assert.Equal(2, syncHistories.Count);
        Assert.Equal("Warning", syncHistories[0].Status);
        Assert.Equal("Success", syncHistories[1].Status);
    }

    private sealed class InventoryDataServiceTestScope : IAsyncDisposable
    {
        private readonly string _applicationDirectoryPath;

        private InventoryDataServiceTestScope(
            SqliteAppDbContextFactory dbContextFactory,
            InventoryDataService service,
            string applicationDirectoryPath)
        {
            DbContextFactory = dbContextFactory;
            Service = service;
            _applicationDirectoryPath = applicationDirectoryPath;
        }

        public SqliteAppDbContextFactory DbContextFactory { get; }

        public InventoryDataService Service { get; }

        public static async Task<InventoryDataServiceTestScope> CreateAsync()
        {
            var localStorageSettings = new LocalStorageSettings
            {
                ApplicationDirectoryName = "WaptInventory.DataService.Tests." + Guid.NewGuid().ToString("N"),
                DataDirectoryName = "Data",
                LogsDirectoryName = "Logs",
                DatabaseFileName = "waptinventory-dataservice-tests.db",
            };

            var dbSettings = new DatabaseSettings
            {
                ApplicationDirectoryName = localStorageSettings.ApplicationDirectoryName,
                DataDirectoryName = localStorageSettings.DataDirectoryName,
                DatabaseFileName = localStorageSettings.DatabaseFileName,
            };

            var dbContextFactory = new SqliteAppDbContextFactory(dbSettings);
            var databaseInitializer = new DatabaseInitializer(dbContextFactory);
            await databaseInitializer.InitializeAsync();

            var service = new InventoryDataService(dbContextFactory);
            return new InventoryDataServiceTestScope(
                dbContextFactory,
                service,
                localStorageSettings.GetApplicationDirectoryPath());
        }

        public ValueTask DisposeAsync()
        {
            try
            {
                if (Directory.Exists(_applicationDirectoryPath))
                {
                    Directory.Delete(_applicationDirectoryPath, true);
                }
            }
            catch
            {
            }

            return ValueTask.CompletedTask;
        }
    }
}