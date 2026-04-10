using WaptInventory.Core.Settings;
using WaptInventory.Infrastructure.Data;
using WaptInventory.Infrastructure.Services;
using Xunit;

namespace WaptInventory.Infrastructure.Tests;

public sealed class ApplicationSettingsServiceTests
{
    [Fact]
    public async Task GetWaptApplicationSettingsAsync_PreservesStoredExecutableModeWithoutInjectingFallbackScript()
    {
        using var scope = new TestScope();
        var service = scope.CreateService(new WaptApplicationSettings
        {
            BridgeScriptPath = Path.Combine(scope.TempDirectoryPath, "env-bridge.py"),
            WorkingDirectory = Path.Combine(scope.TempDirectoryPath, "env-workdir"),
            PythonExecutablePath = "python.exe",
            VerifySsl = true,
            TimeoutSeconds = 90,
        });
        var storedBridgeExecutablePath = Path.Combine(scope.TempDirectoryPath, "custom-bridge.exe");

        await service.SaveWaptApplicationSettingsAsync(new WaptApplicationSettings
        {
            BridgeExecutablePath = storedBridgeExecutablePath,
            PythonExecutablePath = "python.exe",
            VerifySsl = true,
            TimeoutSeconds = 90,
        });

        var settings = await service.GetWaptApplicationSettingsAsync();

        Assert.Equal(storedBridgeExecutablePath, settings.BridgeExecutablePath);
        Assert.Null(settings.BridgeScriptPath);
        Assert.Null(settings.WorkingDirectory);
    }

    [Fact]
    public async Task GetWaptApplicationSettingsAsync_UsesStartupFallbackBridgeScript_WhenNoStoredTechnicalOverrideExists()
    {
        using var scope = new TestScope();
        var fallbackBridgeScriptPath = Path.Combine(scope.TempDirectoryPath, "env-bridge.py");
        var fallbackWorkingDirectory = Path.Combine(scope.TempDirectoryPath, "env-workdir");
        var service = scope.CreateService(new WaptApplicationSettings
        {
            BridgeScriptPath = fallbackBridgeScriptPath,
            WorkingDirectory = fallbackWorkingDirectory,
            PythonExecutablePath = "python.exe",
            VerifySsl = true,
            TimeoutSeconds = 90,
        });

        var settings = await service.GetWaptApplicationSettingsAsync();

        Assert.Equal(fallbackBridgeScriptPath, settings.BridgeScriptPath);
        Assert.Equal(fallbackWorkingDirectory, settings.WorkingDirectory);
    }

    private sealed class TestScope : IDisposable
    {
        private readonly string _applicationDirectoryPath;

        public TestScope()
        {
            TempDirectoryPath = Path.Combine(Path.GetTempPath(), "WaptInventory.ApplicationSettings.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(TempDirectoryPath);

            LocalStorageSettings = new LocalStorageSettings
            {
                ApplicationDirectoryName = "WaptInventory.ApplicationSettings.Tests." + Guid.NewGuid().ToString("N"),
                DataDirectoryName = "Data",
                LogsDirectoryName = "Logs",
                DatabaseFileName = "waptinventory-tests.db",
            };

            var databaseSettings = new DatabaseSettings
            {
                ApplicationDirectoryName = LocalStorageSettings.ApplicationDirectoryName,
                DataDirectoryName = LocalStorageSettings.DataDirectoryName,
                DatabaseFileName = LocalStorageSettings.DatabaseFileName,
            };

            DbContextFactory = new SqliteAppDbContextFactory(databaseSettings);
            new DatabaseInitializer(DbContextFactory).InitializeAsync().GetAwaiter().GetResult();
            _applicationDirectoryPath = LocalStorageSettings.GetApplicationDirectoryPath();
        }

        public string TempDirectoryPath { get; }

        public LocalStorageSettings LocalStorageSettings { get; }

        public SqliteAppDbContextFactory DbContextFactory { get; }

        public ApplicationSettingsService CreateService(WaptApplicationSettings startupFallbackSettings)
        {
            return new ApplicationSettingsService(DbContextFactory, startupFallbackSettings, LocalStorageSettings);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_applicationDirectoryPath))
                {
                    Directory.Delete(_applicationDirectoryPath, recursive: true);
                }
            }
            catch
            {
            }

            try
            {
                if (Directory.Exists(TempDirectoryPath))
                {
                    Directory.Delete(TempDirectoryPath, recursive: true);
                }
            }
            catch
            {
            }
        }
    }
}
