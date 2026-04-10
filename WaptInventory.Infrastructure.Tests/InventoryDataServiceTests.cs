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

    [Fact]
    public async Task LightweightInventoryQueries_ReturnDashboardCounts_AndMachineOuPaths()
    {
        await using var testScope = await InventoryDataServiceTestScope.CreateAsync();

        await using (var dbContext = testScope.DbContextFactory.CreateDbContext())
        {
            var package = new Package
            {
                Identifier = "cd48-browser",
                DisplayName = "CD48 Browser",
                RepositoryVersion = "1.0.0",
                LastSeenAtUtc = DateTimeOffset.Parse("2026-04-03T09:00:00Z"),
            };

            var machineWithPackage = new Machine
            {
                Hostname = "PC-01",
                FullyQualifiedDomainName = "pc-01.contoso.local",
                Site = "Paris",
                OrganizationalUnit = "OU=Workstations,OU=Paris,DC=contoso,DC=local",
                DirectoryDistinguishedName = "CN=PC-01,OU=Workstations,OU=Paris,DC=contoso,DC=local",
                Status = "CONNECTED",
                LastSeenAtUtc = DateTimeOffset.Parse("2026-04-03T09:15:00Z"),
            };

            machineWithPackage.MachinePackages.Add(new MachinePackage
            {
                Machine = machineWithPackage,
                Package = package,
                InstalledVersion = "1.0.0",
                LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T09:10:00Z"),
            });

            dbContext.Machines.Add(machineWithPackage);
            dbContext.Machines.Add(new Machine
            {
                Hostname = "PC-02",
                FullyQualifiedDomainName = "pc-02.contoso.local",
                Site = "Lille",
                Status = "DISCONNECTED",
                LastSeenAtUtc = DateTimeOffset.Parse("2026-04-03T08:00:00Z"),
            });

            await dbContext.SaveChangesAsync();
        }

        var summary = await testScope.Service.GetDashboardSummaryAsync();
        var machineOverviews = await testScope.Service.GetMachineOverviewsAsync();
        var packageOverviews = await testScope.Service.GetPackageOverviewsAsync();

        Assert.Equal(2, summary.MachineCount);
        Assert.Equal(1, summary.PackageCount);
        Assert.Equal(1, summary.InstallationCount);

        var machineOverview = Assert.Single(machineOverviews, machine => machine.Name == "PC-01");
        Assert.Equal("Paris", machineOverview.Site);
        Assert.Equal("CONNECTED", machineOverview.Status);
        Assert.Equal("Paris > Workstations", machineOverview.OrganizationalUnitDisplayPath);
        Assert.Equal(1, machineOverview.PackageCount);

        var packageOverview = Assert.Single(packageOverviews);
        Assert.Equal("cd48-browser", packageOverview.Identifier);
        Assert.Equal(1, packageOverview.MachineCount);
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