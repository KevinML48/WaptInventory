using System.Windows;
using System.IO;
using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Desktop.Services;
using WaptInventory.Desktop.ViewModels;
using WaptInventory.Infrastructure.Data;
using WaptInventory.Infrastructure.Services;
using WaptInventory.WaptBridge.Settings;
using WaptInventory.WaptBridge.Services;

namespace WaptInventory.Desktop;

public partial class App : Application
{
	protected override async void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);
		var localStorageSettings = new LocalStorageSettings();
		var applicationExceptionHandler = new ApplicationExceptionHandler(localStorageSettings);
		applicationExceptionHandler.RegisterGlobalHandlers(this);

		try
		{
			var databaseSettings = new DatabaseSettings
			{
				ApplicationDirectoryName = localStorageSettings.ApplicationDirectoryName,
				DataDirectoryName = localStorageSettings.DataDirectoryName,
				DatabaseFileName = localStorageSettings.DatabaseFileName,
			};
			var dbContextFactory = new SqliteAppDbContextFactory(databaseSettings);
			IDatabaseInitializer databaseInitializer = new DatabaseInitializer(dbContextFactory);
			IInventoryDataService inventoryDataService = new InventoryDataService(dbContextFactory);
			IApplicationSettingsService applicationSettingsService = new ApplicationSettingsService(
				dbContextFactory,
				CreateStartupFallbackSettings(),
				localStorageSettings);
			IBridgeRunner bridgeRunner = new ProcessBridgeRunner(new BridgeRunnerSettings
			{
				ApplicationDirectoryName = localStorageSettings.ApplicationDirectoryName,
				LogsDirectoryName = localStorageSettings.LogsDirectoryName,
			});
			ILocalWaptPrivateKeySecretProvider localWaptPrivateKeySecretProvider = new WaptLocalPrivateKeySecretDialogService();
			IWaptBridgeExecutionService waptBridgeExecutionService = new WaptBridgeExecutionService(
				bridgeRunner,
				localWaptPrivateKeySecretProvider);
			IWaptConnectionTestService waptConnectionTestService = new WaptConnectionTestService(waptBridgeExecutionService);
			IInventorySynchronizationService inventorySynchronizationService = new InventorySynchronizationService(
				dbContextFactory,
				applicationSettingsService,
				waptBridgeExecutionService);
			var inventoryViewRefreshService = new InventoryViewRefreshService();

			await databaseInitializer.InitializeAsync();

			var viewModelFactories = new Dictionary<string, Func<ViewModelBase>>(StringComparer.Ordinal);
			var navigationService = new NavigationService(viewModelFactories);

			var packagesViewModel = new PackagesViewModel(inventoryDataService, navigationService);
			var machinesViewModel = new MachinesViewModel(inventoryDataService, navigationService);
			var settingsViewModel = new SettingsViewModel(
				applicationSettingsService,
				inventoryDataService,
				applicationExceptionHandler,
				waptConnectionTestService);
			var dashboardViewModel = new DashboardViewModel(
				inventoryDataService,
				inventorySynchronizationService,
				inventoryViewRefreshService,
				applicationExceptionHandler,
				localStorageSettings);

			inventoryViewRefreshService.Register(packagesViewModel.InitializeAsync);
			inventoryViewRefreshService.Register(machinesViewModel.InitializeAsync);
			inventoryViewRefreshService.Register(settingsViewModel.InitializeAsync);

			await Task.WhenAll(
				packagesViewModel.InitializeAsync(),
				machinesViewModel.InitializeAsync(),
				settingsViewModel.InitializeAsync(),
				dashboardViewModel.InitializeAsync());

			viewModelFactories[MainWindowViewModel.DashboardViewKey] = () => dashboardViewModel;
			viewModelFactories[MainWindowViewModel.PackagesViewKey] = () => packagesViewModel;
			viewModelFactories[MainWindowViewModel.MachinesViewKey] = () => machinesViewModel;
			viewModelFactories[MainWindowViewModel.SettingsViewKey] = () => settingsViewModel;

			var mainWindowViewModel = new MainWindowViewModel(navigationService);
			var mainWindow = new MainWindow
			{
				DataContext = mainWindowViewModel,
			};

			MainWindow = mainWindow;
			mainWindow.Show();
		}
		catch (Exception exception)
		{
			applicationExceptionHandler.Handle(exception, "L'application n'a pas pu demarrer correctement.", true);
		}
	}

	private static WaptApplicationSettings CreateStartupFallbackSettings()
	{
		var defaultBridgeScriptPath = ResolveDefaultBridgeScriptPath();
		var defaultBridgeWorkingDirectory = ResolveDefaultBridgeWorkingDirectory(defaultBridgeScriptPath);

		var startupSettings = new WaptApplicationSettings
		{
			BridgeExecutablePath = ReadEnvironmentValue("WAPTINVENTORY_WAPT_EXECUTABLE"),
			PythonExecutablePath = ReadEnvironmentValue("WAPTINVENTORY_WAPT_PYTHON")
				?? WaptInstalledConfigurationResolver.ResolveLocalWaptPythonExecutablePath()
				?? "python.exe",
			BridgeScriptPath = ReadEnvironmentValue("WAPTINVENTORY_WAPT_SCRIPT") ?? defaultBridgeScriptPath,
			ClientPkcs12Path = ReadEnvironmentValue(WaptBridgeEnvironmentVariables.ClientPkcs12Path),
			ClientPkcs12Password = ReadSecretEnvironmentValue(WaptBridgeEnvironmentVariables.ClientPkcs12Password),
			ClientCertificatePath = ReadEnvironmentValue("WAPTINVENTORY_WAPT_CLIENT_CERT"),
			ClientPrivateKeyPath = ReadEnvironmentValue("WAPTINVENTORY_WAPT_CLIENT_KEY"),
			ServerCertificateAuthorityPath = ReadEnvironmentValue("WAPTINVENTORY_WAPT_CA_CERT"),
			VerifySsl = ReadSslVerificationFromEnvironment(),
			BridgeArguments = ReadEnvironmentValue("WAPTINVENTORY_WAPT_ARGS"),
			WorkingDirectory = ReadEnvironmentValue("WAPTINVENTORY_WAPT_WORKDIR") ?? defaultBridgeWorkingDirectory,
			WaptServerUrl = ReadEnvironmentValue("WAPTINVENTORY_WAPT_SERVER_URL"),
			ConnectionProfileName = ReadEnvironmentValue("WAPTINVENTORY_WAPT_PROFILE_NAME"),
			UserName = ReadEnvironmentValue("WAPTINVENTORY_WAPT_USERNAME") ?? ReadEnvironmentValue("WAPT_USERNAME"),
			ConnectionPassword = ReadSecretEnvironmentValue("WAPTINVENTORY_WAPT_PASSWORD") ?? ReadSecretEnvironmentValue("WAPT_PASSWORD"),
			TimeoutSeconds = ReadTimeoutFromEnvironment(),
		};

		return startupSettings;
	}

	private static string? ReadEnvironmentValue(string variableName)
	{
		var value = Environment.GetEnvironmentVariable(variableName);
		return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
	}

	private static string? ReadSecretEnvironmentValue(string variableName)
	{
		var value = Environment.GetEnvironmentVariable(variableName);
		return string.IsNullOrEmpty(value) ? null : value;
	}

	private static int ReadTimeoutFromEnvironment()
	{
		var timeoutValue = ReadEnvironmentValue("WAPTINVENTORY_WAPT_TIMEOUT_SECONDS");

		return int.TryParse(timeoutValue, out var timeoutSeconds) && timeoutSeconds > 0
			? timeoutSeconds
			: 90;
	}

	private static bool ReadSslVerificationFromEnvironment()
	{
		var value = ReadEnvironmentValue("WAPTINVENTORY_WAPT_VERIFY_SSL");

		return value?.ToUpperInvariant() switch
		{
			"1" or "TRUE" or "YES" or "ON" => true,
			"0" or "FALSE" or "NO" or "OFF" => false,
			_ => true,
		};
	}

	private static string? ResolveDefaultBridgeScriptPath()
	{
		var candidateRelativePaths = new[]
		{
			Path.Combine("scripts", "wapt_inventory_bridge.py"),
			Path.Combine("WaptInventory.WaptBridge", "scripts", "wapt_inventory_bridge.py"),
		};

		foreach (var candidateRelativePath in candidateRelativePaths)
		{
			var directCandidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, candidateRelativePath));
			if (File.Exists(directCandidate))
			{
				return directCandidate;
			}
		}

		var currentDirectory = new DirectoryInfo(AppContext.BaseDirectory);

		for (var depth = 0; currentDirectory is not null && depth < 8; depth++)
		{
			foreach (var candidateRelativePath in candidateRelativePaths)
			{
				var candidate = Path.Combine(currentDirectory.FullName, candidateRelativePath);
				if (File.Exists(candidate))
				{
					return candidate;
				}
			}

			currentDirectory = currentDirectory.Parent;
		}

		return null;
	}

	private static string? ResolveDefaultBridgeWorkingDirectory(string? bridgeScriptPath)
	{
		return string.IsNullOrWhiteSpace(bridgeScriptPath)
			? null
			: Path.GetDirectoryName(bridgeScriptPath);
	}
}

