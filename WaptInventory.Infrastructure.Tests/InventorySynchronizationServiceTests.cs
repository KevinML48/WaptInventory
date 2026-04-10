using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using WaptInventory.Core.Models;
using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Infrastructure.Data;
using WaptInventory.Infrastructure.Services;
using Xunit;

namespace WaptInventory.Infrastructure.Tests;

[Collection(EnvironmentVariableTestCollection.Name)]
public sealed class InventorySynchronizationServiceTests
{
    [Fact]
    public async Task SynchronizeAsync_IgnoresMachineWithoutUsableName()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "   ",
                    FullyQualifiedDomainName = null,
                    WaptHostId = null,
                    Packages = []
                }
            ]
        });

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Warning, result.State);
        Assert.Equal(0, result.MachinesProcessedCount);
        Assert.Equal(1, result.IgnoredMachinesCount);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        Assert.Empty(await dbContext.Machines.ToListAsync());
    }

    [Fact]
    public async Task SynchronizeAsync_IgnoresPackageWithoutIdentifier()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "PC-01",
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "   ",
                            InstalledVersion = "1.0.0",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T09:00:00Z")
                        }
                    ]
                }
            ]
        });

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Warning, result.State);
        Assert.Equal(1, result.MachinesProcessedCount);
        Assert.Equal(0, result.PackagesProcessedCount);
        Assert.Equal(1, result.IgnoredPackagesCount);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var machine = await dbContext.Machines.Include(item => item.MachinePackages).SingleAsync();
        Assert.Equal("PC-01", machine.Hostname);
        Assert.Empty(machine.MachinePackages);
        Assert.Empty(await dbContext.Packages.ToListAsync());
    }

    [Fact]
    public async Task SynchronizeAsync_MergesSimpleDuplicateMachinesAndPackages()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "PC-01",
                    WaptHostId = "host-1",
                    LastContactAtUtc = DateTimeOffset.Parse("2026-04-03T09:00:00Z"),
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-firefox-esr",
                            DisplayName = "Firefox ESR",
                            InstalledVersion = "115.19.0-0",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T08:00:00Z")
                        }
                    ]
                },
                new WaptMachineSnapshot
                {
                    Hostname = "PC-01",
                    WaptHostId = "host-1",
                    OperatingSystem = "Windows 11",
                    LastContactAtUtc = DateTimeOffset.Parse("2026-04-03T09:30:00Z"),
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-firefox-esr",
                            DisplayName = "Mozilla Firefox ESR",
                            RepositoryVersion = "115.20.0-0",
                            InstalledVersion = "115.20.0-0",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T09:25:00Z")
                        }
                    ]
                }
            ]
        });

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Warning, result.State);
        Assert.Equal(1, result.MachinesProcessedCount);
        Assert.Equal(1, result.PackagesProcessedCount);
        Assert.Equal(1, result.IgnoredMachinesCount);
        Assert.Equal(1, result.IgnoredPackagesCount);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var machine = await dbContext.Machines.Include(item => item.MachinePackages).SingleAsync();
        var package = await dbContext.Packages.SingleAsync();
        var machinePackage = Assert.Single(machine.MachinePackages);

        Assert.Equal("PC-01", machine.Hostname);
        Assert.Equal("host-1", machine.WaptHostId);
        Assert.Equal("Windows 11", machine.OperatingSystem);
        Assert.Equal(DateTimeOffset.Parse("2026-04-03T09:30:00Z"), machine.LastSeenAtUtc);
        Assert.Equal("Mozilla Firefox ESR", package.DisplayName);
        Assert.Equal("115.20.0-0", package.RepositoryVersion);
        Assert.Equal("115.20.0-0", machinePackage.InstalledVersion);
    }

    [Fact]
    public async Task SynchronizeAsync_PersistsOnlyValidRows_WhenSnapshotIsPartiallyInvalid()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "PC-VALID-01",
                    LastContactAtUtc = DateTimeOffset.Parse("2026-04-03T09:00:00Z"),
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-valid",
                            InstalledVersion = "1.2.3",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T08:50:00Z")
                        },
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-missing-version",
                            InstalledVersion = "   ",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T08:40:00Z")
                        }
                    ]
                },
                new WaptMachineSnapshot
                {
                    Hostname = " ",
                    Packages = []
                }
            ]
        });

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Warning, result.State);
        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.MachinesProcessedCount);
        Assert.Equal(1, result.PackagesProcessedCount);
        Assert.Equal(1, result.IgnoredMachinesCount);
        Assert.Equal(1, result.IgnoredPackagesCount);
        Assert.True(result.AnomaliesCount >= 2);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        Assert.Single(await dbContext.Machines.ToListAsync());
        Assert.Single(await dbContext.Packages.ToListAsync());

        var syncHistory = await dbContext.SyncHistories.SingleAsync();
        Assert.Equal("Warning", syncHistory.Status);
        Assert.Equal(2, syncHistory.IgnoredElementsCount);
        Assert.True(syncHistory.AnomaliesCount >= 2);
    }

    [Fact]
    public async Task SynchronizeAsync_FiltersNonCd48Packages_AndPersistsMachineDirectoryMetadata()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "PC-OU-01",
                    WaptHostId = "host-ou-01",
                    Site = "Paris",
                    OrganizationalUnit = "OU=Workstations,OU=Paris,DC=contoso,DC=local",
                    DirectoryDistinguishedName = "CN=PC-OU-01,OU=Workstations,OU=Paris,DC=contoso,DC=local",
                    Status = "CONNECTED",
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-browser",
                            InstalledVersion = "1.0.0",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T09:30:00Z")
                        },
                        new WaptPackageSnapshot
                        {
                            Identifier = "legacy-browser",
                            InstalledVersion = "9.9.9",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T09:31:00Z")
                        }
                    ]
                }
            ]
        });

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Success, result.State);
        Assert.Equal(1, result.MachinesProcessedCount);
        Assert.Equal(1, result.PackagesProcessedCount);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var machine = await dbContext.Machines.Include(item => item.MachinePackages).SingleAsync();
        var package = await dbContext.Packages.SingleAsync();

        Assert.Equal("Paris", machine.Site);
        Assert.Equal("OU=Workstations,OU=Paris,DC=contoso,DC=local", machine.OrganizationalUnit);
        Assert.Equal("CN=PC-OU-01,OU=Workstations,OU=Paris,DC=contoso,DC=local", machine.DirectoryDistinguishedName);
        Assert.Equal("CONNECTED", machine.Status);
        Assert.Single(machine.MachinePackages);
        Assert.Equal("cd48-browser", package.Identifier);
    }

    [Fact]
    public async Task SynchronizeAsync_LeavesExistingInventoryUntouched_WhenBridgeFails()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeResult: BridgeExecutionResult<WaptInventorySnapshot>.Failure(
                BridgeExecutionFailureKind.InvalidJson,
                "bridge test failure",
                "not-json",
                string.Empty,
                0,
                TimeSpan.FromMilliseconds(10)));

        await testScope.SeedInventoryAsync();

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Failed, result.State);
        Assert.False(result.IsSuccess);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var machines = await dbContext.Machines.Include(item => item.MachinePackages).ToListAsync();
        var packages = await dbContext.Packages.ToListAsync();

        Assert.Single(machines);
        Assert.Single(packages);
        Assert.Single(machines[0].MachinePackages);

        var syncHistory = await dbContext.SyncHistories.SingleAsync();
        Assert.Equal("Error", syncHistory.Status);
        Assert.Contains("reponse non exploitable", syncHistory.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynchronizeAsync_RepairsStaleStoredBridgeScriptPath_WithPortableDefault()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            settings: new WaptApplicationSettings
            {
                BridgeScriptPath = "missing\\wapt_inventory_bridge.py",
                PythonExecutablePath = "python.exe",
                TimeoutSeconds = 5,
                WaptServerUrl = "https://wapt.example.local/",
            });
        var defaultBridgeScriptPath = WaptInstalledConfigurationResolver.ResolveDefaultBridgeScriptPath();

        Assert.False(string.IsNullOrWhiteSpace(defaultBridgeScriptPath));

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Success, result.State);
        Assert.True(result.IsSuccess);
        Assert.NotNull(testScope.BridgeRunner.LastRequest);
        Assert.Equal(defaultBridgeScriptPath, testScope.BridgeRunner.LastRequest!.Arguments[0]);
        Assert.Equal(Path.GetDirectoryName(defaultBridgeScriptPath), testScope.BridgeRunner.LastRequest.WorkingDirectory);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var syncHistory = await dbContext.SyncHistories.SingleAsync();
        Assert.Equal("Success", syncHistory.Status);
        Assert.True(string.IsNullOrWhiteSpace(syncHistory.ErrorMessage));
    }

    [Fact]
    public async Task SynchronizeAsync_StoresFriendlyNetworkMessage_WhenBridgeCannotReachServer()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeResult: BridgeExecutionResult<WaptInventorySnapshot>.Failure(
                BridgeExecutionFailureKind.ProcessFailed,
                "The external process returned a non-zero exit code (3).",
                string.Empty,
                "[error] Unable to reach the WAPT server at https://wapt.example.local/api/v1/hosts: [Errno 11001] getaddrinfo failed",
                3,
                TimeSpan.FromMilliseconds(10)));

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Failed, result.State);
        Assert.Contains("serveur WAPT est inaccessible", result.Message, StringComparison.OrdinalIgnoreCase);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var syncHistory = await dbContext.SyncHistories.SingleAsync();
        Assert.Contains("serveur WAPT est inaccessible", syncHistory.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynchronizeAsync_StoresServerSideCertificateRefusalMessage_WhenLocalWaptProfileIsAcceptedLocallyButRefusedByServer()
    {
        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeResult: BridgeExecutionResult<WaptInventorySnapshot>.Failure(
                BridgeExecutionFailureKind.ProcessFailed,
                "The external process returned a non-zero exit code (4).",
                string.Empty,
                "[error] The local WAPT client certificate was refused by the server at https://wapt.example.local/api/v1/hosts (HTTP 400). error_code=local_wapt_client_certificate_refused <html><title>400 The SSL certificate error</title></html>",
                4,
                TimeSpan.FromMilliseconds(10)));

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Failed, result.State);
        Assert.Contains("profil WAPT local a bien ete trouve", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("serveur WAPT refuse encore le certificat client", result.Message, StringComparison.OrdinalIgnoreCase);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var syncHistory = await dbContext.SyncHistories.SingleAsync();
        Assert.Contains("profil WAPT local a bien ete trouve", syncHistory.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cote serveur", syncHistory.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynchronizeAsync_ContinuesWithWarning_WhenBridgeReportsHostLevelInstalledPackageWarnings()
    {
        var snapshot = new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "PC-01",
                    WaptHostId = "host-01",
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-firefox",
                            InstalledVersion = "1.0.0",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-03T09:30:00Z")
                        }
                    ]
                },
                new WaptMachineSnapshot
                {
                    Hostname = "PC-02",
                    WaptHostId = "host-02",
                    Packages = []
                }
            ]
        };

        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeResult: BridgeExecutionResult<WaptInventorySnapshot>.Success(
                snapshot,
                JsonSerializer.Serialize(snapshot),
                "[warn] Unable to retrieve installed packages for host host-02: The installed_packages payload for host host-02 is not a JSON array.\n",
                0,
                TimeSpan.FromMilliseconds(10)));

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Warning, result.State);
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.MachinesProcessedCount);
        Assert.Equal(1, result.PackagesProcessedCount);
        Assert.True(result.AnomaliesCount >= 1);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var syncHistory = await dbContext.SyncHistories.SingleAsync();
        Assert.Equal("Warning", syncHistory.Status);

        var logContent = await File.ReadAllTextAsync(testScope.LogFilePath);
        Assert.Contains("Synchronization bridge warnings", logContent, StringComparison.Ordinal);
        Assert.Contains("host host-02", logContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynchronizeAsync_UsesResolvedAutomaticLocalSettings_WhenPersistedAutomaticSettingsDoNotStoreServerUrl()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var bridgeRunner = new StubBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            new WaptInventorySnapshot
            {
                ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
                Machines =
                [
                    new WaptMachineSnapshot
                    {
                        Hostname = "PC-LOCAL-01",
                        Packages = []
                    }
                ]
            },
            "{}",
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(5)));

        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeRunner: bridgeRunner,
            settings: CreateAutomaticLocalModeSettings(tempDirectory));

        var result = await testScope.Service.SynchronizeAsync();

        Assert.Equal(InventorySynchronizationState.Success, result.State);
        Assert.True(result.IsSuccess);
        Assert.NotNull(testScope.BridgeRunner.LastRequest);
        Assert.Equal(
            WaptAuthenticationMode.AutomaticFromLocalWapt.ToString(),
            testScope.BridgeRunner.LastRequest!.EnvironmentVariables[WaptBridgeEnvironmentVariables.AuthenticationMode]);
        Assert.Equal(
            "admin-wapt",
            testScope.BridgeRunner.LastRequest.EnvironmentVariables[WaptBridgeEnvironmentVariables.UserName]);
        Assert.Equal(
            "admin-secret",
            testScope.BridgeRunner.LastRequest.EnvironmentVariables["WAPT_PASSWORD"]);

        var logContent = await File.ReadAllTextAsync(testScope.LogFilePath);
        Assert.Contains("StoredServerUrlPresent: no", logContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ResolvedAuthenticationMode: AutomaticFromLocalWapt", logContent, StringComparison.Ordinal);
        Assert.Contains("ResolvedServerUrl: https://wapt.example.local", logContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ResolvedUserNamePresent: yes", logContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ResolvedConnectionPasswordPresent: yes", logContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynchronizeAsync_UsesSameResolvedBridgeConfiguration_AsConnectionTest_ForAutomaticLocalMode()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var settings = CreateAutomaticLocalModeSettings(tempDirectory);

        var connectionRunner = new CapturingConnectionBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            new WaptInventorySnapshot
            {
                ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Machines = [new WaptMachineSnapshot { Hostname = "PC-LOCAL-01", Packages = [] }],
            },
            "{}",
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(5)));
        var connectionService = new WaptConnectionTestService(
            new WaptBridgeExecutionService(connectionRunner, new StubLocalWaptPrivateKeySecretProvider()));

        var synchronizationRunner = new StubBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            new WaptInventorySnapshot
            {
                ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Machines = [new WaptMachineSnapshot { Hostname = "PC-LOCAL-01", Packages = [] }],
            },
            "{}",
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(5)));

        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeRunner: synchronizationRunner,
            settings: settings);

        var connectionResult = await connectionService.TestConnectionAsync(settings);
        var synchronizationResult = await testScope.Service.SynchronizeAsync();

        Assert.True(connectionResult.IsSuccess);
        Assert.True(synchronizationResult.IsSuccess);
        Assert.NotNull(connectionRunner.LastRequest);
        Assert.NotNull(testScope.BridgeRunner.LastRequest);

        var testRequest = connectionRunner.LastRequest!;
        var synchronizationRequest = testScope.BridgeRunner.LastRequest!;

        Assert.Equal(testRequest.ExecutablePath, synchronizationRequest.ExecutablePath);
        Assert.Equal(testRequest.WorkingDirectory, synchronizationRequest.WorkingDirectory);
        Assert.Equal(testRequest.Timeout, synchronizationRequest.Timeout);
        Assert.Equal(testRequest.Arguments[0], synchronizationRequest.Arguments[0]);
        Assert.Equal(
            testRequest.EnvironmentVariables.OrderBy(entry => entry.Key).ToArray(),
            synchronizationRequest.EnvironmentVariables.OrderBy(entry => entry.Key).ToArray());
    }

    [Fact]
    public async Task SynchronizeSampleAsync_UsesLimitedBridgeArguments_AndReplacesTheLocalCacheWithTheSample()
    {
        var sampleSnapshot = new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-10T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "PC-SAMPLE-01",
                    WaptHostId = "host-sample-01",
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-sample-01",
                            InstalledVersion = "1.0.0",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-10T09:55:00Z")
                        }
                    ]
                }
            ]
        };

        var bridgeRunner = new StubBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            sampleSnapshot,
            JsonSerializer.Serialize(sampleSnapshot),
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(10)));

        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeRunner: bridgeRunner,
            settings: new WaptApplicationSettings
            {
                BridgeExecutablePath = Environment.ProcessPath ?? "dotnet",
                WorkingDirectory = AppContext.BaseDirectory,
                TimeoutSeconds = 5,
                BridgeArguments = "--password-env WAPT_PASSWORD",
                WaptServerUrl = "https://wapt.example.local/",
                UserName = "svc-wapt",
                ConnectionPassword = "sample-secret",
            });

        await testScope.SeedInventoryAsync();

        var result = await testScope.Service.SynchronizeSampleAsync();

        Assert.Equal(InventorySynchronizationState.Success, result.State);
        Assert.Contains("Echantillon WAPT charge", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(testScope.BridgeRunner.LastRequest);
        Assert.Contains("--host-limit", testScope.BridgeRunner.LastRequest!.Arguments);
        Assert.Contains("10", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("--max-workers", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("2", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("--recent-first", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("--package-prefix", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("cd48", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("--skip-repository-catalog", testScope.BridgeRunner.LastRequest.Arguments);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var machines = await dbContext.Machines.Include(item => item.MachinePackages).ToListAsync();
        var packages = await dbContext.Packages.ToListAsync();
        var syncHistory = await dbContext.SyncHistories.SingleAsync();

        var machine = Assert.Single(machines);
        Assert.Equal("PC-SAMPLE-01", machine.Hostname);
        Assert.Equal("host-sample-01", machine.WaptHostId);
        Assert.Single(machine.MachinePackages);
        Assert.Single(packages);
        Assert.Equal("cd48-sample-01", packages[0].Identifier);
        Assert.Contains("Echantillon WAPT charge", syncHistory.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynchronizeMachinesOnlyAsync_ReplacesLocalCacheWithoutPersistingPackages()
    {
        var machinesOnlySnapshot = new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.Parse("2026-04-10T10:00:00Z"),
            Machines =
            [
                new WaptMachineSnapshot
                {
                    Hostname = "PC-MACHINES-ONLY-01",
                    WaptHostId = "host-machines-only-01",
                    Site = "Lille",
                    OrganizationalUnit = "OU=Workstations,OU=Lille,DC=contoso,DC=local",
                    DirectoryDistinguishedName = "CN=PC-MACHINES-ONLY-01,OU=Workstations,OU=Lille,DC=contoso,DC=local",
                    Status = "DISCONNECTED",
                    Packages =
                    [
                        new WaptPackageSnapshot
                        {
                            Identifier = "cd48-should-be-ignored",
                            InstalledVersion = "1.0.0",
                            LastReportedAtUtc = DateTimeOffset.Parse("2026-04-10T09:55:00Z")
                        }
                    ]
                }
            ]
        };

        var bridgeRunner = new StubBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            machinesOnlySnapshot,
            JsonSerializer.Serialize(machinesOnlySnapshot),
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(10)));

        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(bridgeRunner: bridgeRunner);
        await testScope.SeedInventoryAsync();

        var result = await testScope.Service.SynchronizeMachinesOnlyAsync();

        Assert.Equal(InventorySynchronizationState.Success, result.State);
        Assert.Equal(1, result.MachinesProcessedCount);
        Assert.Equal(0, result.PackagesProcessedCount);
        Assert.NotNull(testScope.BridgeRunner.LastRequest);
        Assert.Contains("--machines-only", testScope.BridgeRunner.LastRequest!.Arguments);
        Assert.Contains("--skip-repository-catalog", testScope.BridgeRunner.LastRequest.Arguments);

        await using var dbContext = testScope.DbContextFactory.CreateDbContext();
        var machines = await dbContext.Machines.Include(item => item.MachinePackages).ToListAsync();
        var syncHistory = await dbContext.SyncHistories.SingleAsync();

        var machine = Assert.Single(machines);
        Assert.Equal("PC-MACHINES-ONLY-01", machine.Hostname);
        Assert.Equal("Lille", machine.Site);
        Assert.Empty(machine.MachinePackages);
        Assert.Empty(await dbContext.Packages.ToListAsync());
        Assert.Contains("Machines WAPT chargees", syncHistory.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynchronizeSampleAsync_AppendsSampleArguments_WithoutBreakingAutomaticLocalMode()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var bridgeRunner = new StubBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            new WaptInventorySnapshot
            {
                ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Machines = [new WaptMachineSnapshot { Hostname = "PC-LOCAL-01", Packages = [] }],
            },
            "{}",
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(5)));

        await using var testScope = await InventorySynchronizationTestScope.CreateAsync(
            bridgeRunner: bridgeRunner,
            settings: CreateAutomaticLocalModeSettings(tempDirectory));

        var result = await testScope.Service.SynchronizeSampleAsync();

        Assert.True(result.IsSuccess);
        Assert.NotNull(testScope.BridgeRunner.LastRequest);
        Assert.Equal(
            WaptAuthenticationMode.AutomaticFromLocalWapt.ToString(),
            testScope.BridgeRunner.LastRequest!.EnvironmentVariables[WaptBridgeEnvironmentVariables.AuthenticationMode]);
        Assert.Contains("--host-limit", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("10", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("--recent-first", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("--package-prefix", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("cd48", testScope.BridgeRunner.LastRequest.Arguments);
        Assert.Contains("--skip-repository-catalog", testScope.BridgeRunner.LastRequest.Arguments);
    }

    private sealed class InventorySynchronizationTestScope : IAsyncDisposable
    {
        private readonly TestApplicationSettingsService _applicationSettingsService;
        private readonly string _applicationDirectoryPath;

        private InventorySynchronizationTestScope(
            SqliteAppDbContextFactory dbContextFactory,
            InventorySynchronizationService service,
            TestApplicationSettingsService applicationSettingsService,
            StubBridgeRunner bridgeRunner,
            string applicationDirectoryPath)
        {
            DbContextFactory = dbContextFactory;
            Service = service;
            _applicationSettingsService = applicationSettingsService;
            BridgeRunner = bridgeRunner;
            _applicationDirectoryPath = applicationDirectoryPath;
        }

        public SqliteAppDbContextFactory DbContextFactory { get; }

        public InventorySynchronizationService Service { get; }

        public StubBridgeRunner BridgeRunner { get; }

        public string LogFilePath => _applicationSettingsService.GetLocalStorageSettings().GetLogFilePath("inventory-sync.log");

        public static async Task<InventorySynchronizationTestScope> CreateAsync(
            WaptInventorySnapshot? snapshot = null,
            BridgeExecutionResult<WaptInventorySnapshot>? bridgeResult = null,
            StubBridgeRunner? bridgeRunner = null,
            WaptApplicationSettings? settings = null)
        {
            var applicationDirectoryName = "WaptInventory.Tests." + Guid.NewGuid().ToString("N");
            var localStorageSettings = new LocalStorageSettings
            {
                ApplicationDirectoryName = applicationDirectoryName,
                DataDirectoryName = "Data",
                LogsDirectoryName = "Logs",
                DatabaseFileName = "waptinventory-tests.db",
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

            var applicationSettingsService = new TestApplicationSettingsService(localStorageSettings, settings);
            bridgeRunner ??= new StubBridgeRunner(
                bridgeResult ?? BridgeExecutionResult<WaptInventorySnapshot>.Success(
                    snapshot ?? new WaptInventorySnapshot
                    {
                        ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                        GeneratedAtUtc = DateTimeOffset.Parse("2026-04-03T10:00:00Z"),
                        Machines = []
                    },
                    "{}",
                    string.Empty,
                    0,
                    TimeSpan.FromMilliseconds(1)));

            var bridgeExecutionService = new WaptBridgeExecutionService(bridgeRunner, new StubLocalWaptPrivateKeySecretProvider());
            var service = new InventorySynchronizationService(dbContextFactory, applicationSettingsService, bridgeExecutionService);
            return new InventorySynchronizationTestScope(
                dbContextFactory,
                service,
                applicationSettingsService,
                bridgeRunner,
                localStorageSettings.GetApplicationDirectoryPath());
        }

        public async Task SeedInventoryAsync()
        {
            await using var dbContext = DbContextFactory.CreateDbContext();

            var package = new Package
            {
                Identifier = "cd48-existing",
                DisplayName = "Existing package",
                LastSeenAtUtc = DateTimeOffset.Parse("2026-04-02T12:00:00Z")
            };
            var machine = new Machine
            {
                Hostname = "PC-EXISTING-01",
                LastSeenAtUtc = DateTimeOffset.Parse("2026-04-02T12:00:00Z")
            };
            machine.MachinePackages.Add(new MachinePackage
            {
                Machine = machine,
                Package = package,
                InstalledVersion = "9.9.9",
                LastReportedAtUtc = DateTimeOffset.Parse("2026-04-02T12:00:00Z")
            });

            dbContext.Packages.Add(package);
            dbContext.Machines.Add(machine);
            await dbContext.SaveChangesAsync();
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

    private sealed class StubBridgeRunner : IBridgeRunner
    {
        private readonly Func<BridgeExecutionRequest, BridgeExecutionResult<WaptInventorySnapshot>> _resultFactory;

        public StubBridgeRunner(BridgeExecutionResult<WaptInventorySnapshot> result)
            : this(_ => result)
        {
        }

        public StubBridgeRunner(Func<BridgeExecutionRequest, BridgeExecutionResult<WaptInventorySnapshot>> resultFactory)
        {
            _resultFactory = resultFactory;
        }

        public BridgeExecutionRequest? LastRequest { get; private set; }

        public Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(BridgeExecutionRequest request, CancellationToken cancellationToken = default)
        {
            if (typeof(TResponse) != typeof(WaptInventorySnapshot))
            {
                throw new InvalidOperationException($"Unexpected bridge payload type: {typeof(TResponse).FullName}");
            }

            LastRequest = request;
            return Task.FromResult((BridgeExecutionResult<TResponse>)(object)_resultFactory(request));
        }
    }

    private sealed class CapturingConnectionBridgeRunner : IBridgeRunner
    {
        private readonly Func<BridgeExecutionRequest, BridgeExecutionResult<WaptInventorySnapshot>> _resultFactory;

        public CapturingConnectionBridgeRunner(Func<BridgeExecutionRequest, BridgeExecutionResult<WaptInventorySnapshot>> resultFactory)
        {
            _resultFactory = resultFactory;
        }

        public BridgeExecutionRequest? LastRequest { get; private set; }

        public Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(BridgeExecutionRequest request, CancellationToken cancellationToken = default)
        {
            if (typeof(TResponse) != typeof(WaptInventorySnapshot))
            {
                throw new InvalidOperationException($"Unexpected bridge payload type: {typeof(TResponse).FullName}");
            }

            LastRequest = request;
            return Task.FromResult((BridgeExecutionResult<TResponse>)(object)_resultFactory(request));
        }
    }

    private sealed class StubLocalWaptPrivateKeySecretProvider : ILocalWaptPrivateKeySecretProvider
    {
        public string? GetCurrentSecret()
        {
            return null;
        }

        public void ForgetCurrentSecret()
        {
        }

        public Task<LocalWaptPrivateKeySecretPromptResult> PromptAsync(
            LocalWaptPrivateKeySecretPromptRequest request,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(LocalWaptPrivateKeySecretPromptResult.Cancelled());
        }
    }

    private sealed class TestApplicationSettingsService : IApplicationSettingsService
    {
        private readonly LocalStorageSettings _localStorageSettings;
        private readonly WaptApplicationSettings _settings;

        public TestApplicationSettingsService(LocalStorageSettings localStorageSettings, WaptApplicationSettings? settings = null)
        {
            _localStorageSettings = localStorageSettings;
            _settings = settings ?? new WaptApplicationSettings
            {
                BridgeExecutablePath = Environment.ProcessPath ?? "dotnet",
                WorkingDirectory = AppContext.BaseDirectory,
                TimeoutSeconds = 5,
            };
        }

        public Task<WaptApplicationSettings> GetWaptApplicationSettingsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_settings);
        }

        public LocalStorageSettings GetLocalStorageSettings()
        {
            return _localStorageSettings;
        }

        public Task SaveWaptApplicationSettingsAsync(WaptApplicationSettings settings, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private static WaptApplicationSettings CreateAutomaticLocalModeSettings(TempDirectory tempDirectory)
    {
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);

        return new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
            UserName = "admin-wapt",
            ConnectionPassword = "admin-secret",
            TimeoutSeconds = 90,
            VerifySsl = true,
        };
    }

    private static EnvironmentVariableScope CreateAutomaticLocalModeEnvironment(TempDirectory tempDirectory)
    {
        var runtimeDirectory = Path.Combine(tempDirectory.Path, "fake-runtime");
        var configPath = Path.Combine(tempDirectory.Path, "waptconsole.ini");
        var certificatePath = Path.Combine(tempDirectory.Path, "agent.crt");
        var privateKeyPath = Path.Combine(tempDirectory.Path, "agent.pem");
        var serverCaPath = Path.Combine(tempDirectory.Path, "server-ca.crt");
        var runtimePythonPath = Path.Combine(runtimeDirectory, "python.exe");

        Directory.CreateDirectory(runtimeDirectory);
        File.WriteAllText(Path.Combine(runtimeDirectory, "common.py"), "# fake runtime\n");
        File.WriteAllText(runtimePythonPath, string.Empty);
        File.WriteAllText(certificatePath, "certificate");
        File.WriteAllText(privateKeyPath, "private-key");
        File.WriteAllText(serverCaPath, "server-ca");
        File.WriteAllText(
            configPath,
            $"[global]\nwapt_server=https://wapt.example.local\nverify_cert={serverCaPath}\npersonal_certificate_path={certificatePath}\n");

        return new EnvironmentVariableScope(new Dictionary<string, string?>
        {
            [WaptBridgeEnvironmentVariables.ConfigPath] = configPath,
            [WaptBridgeEnvironmentVariables.RuntimeDirectory] = runtimeDirectory,
        });
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WaptInventory.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, true);
                }
            }
            catch
            {
            }
        }
    }

    private sealed class EnvironmentVariableScope : IDisposable
    {
        private readonly Dictionary<string, string?> _originalValues;

        public EnvironmentVariableScope(IReadOnlyDictionary<string, string?> variables)
        {
            _originalValues = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

            foreach (var variable in variables)
            {
                _originalValues[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
            }
        }

        public void Dispose()
        {
            foreach (var originalValue in _originalValues)
            {
                Environment.SetEnvironmentVariable(originalValue.Key, originalValue.Value);
            }
        }
    }
}