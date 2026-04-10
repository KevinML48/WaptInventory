using System.Diagnostics;
using System.IO;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WaptInventory.Core.Models;
using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private const string SampleSummaryPrefix = "Echantillon WAPT charge";
    private const string SuccessStatus = "Success";
    private const string WarningStatus = "Warning";
    private const string ErrorStatus = "Error";
    private const string CancelledStatus = "Cancelled";

    private readonly IInventoryDataService _inventoryDataService;
    private readonly IInventorySynchronizationService _inventorySynchronizationService;
    private readonly InventoryViewRefreshService _inventoryViewRefreshService;
    private readonly ApplicationExceptionHandler _applicationExceptionHandler;
    private List<SyncHistory> _allSyncHistories = new();

    public DashboardViewModel(
        IInventoryDataService inventoryDataService,
        IInventorySynchronizationService inventorySynchronizationService,
        InventoryViewRefreshService inventoryViewRefreshService,
        ApplicationExceptionHandler applicationExceptionHandler,
        LocalStorageSettings localStorageSettings)
    {
        _inventoryDataService = inventoryDataService ?? throw new ArgumentNullException(nameof(inventoryDataService));
        _inventorySynchronizationService = inventorySynchronizationService ?? throw new ArgumentNullException(nameof(inventorySynchronizationService));
        _inventoryViewRefreshService = inventoryViewRefreshService ?? throw new ArgumentNullException(nameof(inventoryViewRefreshService));
        _applicationExceptionHandler = applicationExceptionHandler ?? throw new ArgumentNullException(nameof(applicationExceptionHandler));
        ArgumentNullException.ThrowIfNull(localStorageSettings);

        StatusFilters = new[]
        {
            "Tous les statuts",
            "Success",
            "Warning",
            "Error",
            "Cancelled",
        };

        SyncHistories = new ObservableCollection<SyncHistory>();
        SelectedStatusFilter = StatusFilters[0];
        SynchronizationStatusText = "Aucune lecture WAPT enregistree.";
        LatestSynchronizationStateText = "Aucune lecture WAPT";
        LatestSynchronizationStartedText = "-";
        LatestSynchronizationCompletedText = "-";
        LatestSynchronizationMachinesText = "-";
        LatestSynchronizationPackagesText = "-";
        LatestSynchronizationIgnoredElementsText = "-";
        LatestSynchronizationAnomaliesText = "-";
        LatestSynchronizationSummaryText = "Aucune lecture WAPT enregistree.";
        LatestTechnicalSummaryText = string.Empty;
        LatestDiagnosticCaptionText = string.Empty;
        LogsDirectoryPath = localStorageSettings.GetLogsDirectoryPath();
    }

    public string Title => "Dashboard";

    public string Description => "Consultez les machines et paquets disponibles depuis WAPT. L'application affiche un cache local de consultation mis a jour apres chaque lecture.";

    public IReadOnlyList<string> StatusFilters { get; }

    public ObservableCollection<SyncHistory> SyncHistories { get; }

    public string ResultCountText => SyncHistories.Count switch
    {
        0 => "Aucune lecture",
        1 => "1 lecture",
        _ => $"{SyncHistories.Count} lectures",
    };

    public string LogsDirectoryPath { get; }

    public bool CanSynchronize => !IsSynchronizationInProgress;

    public string SynchronizeButtonText => IsSynchronizationInProgress ? "Mise a jour WAPT..." : "Mettre a jour depuis WAPT";

    public string SynchronizeSampleButtonText => IsSynchronizationInProgress ? "Chargement echantillon..." : "Charger un echantillon WAPT";

    public bool IsProgressVisible => IsSynchronizationInProgress;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var machinesTask = _inventoryDataService.GetMachinesAsync(cancellationToken);
        var packagesTask = _inventoryDataService.GetPackagesAsync(cancellationToken);
        var syncHistoriesTask = _inventoryDataService.GetSyncHistoriesAsync(cancellationToken);

        await Task.WhenAll(machinesTask, packagesTask, syncHistoriesTask);

        var machines = await machinesTask;
        var packages = await packagesTask;
        _allSyncHistories = (await syncHistoriesTask)
            .OrderByDescending(syncHistory => syncHistory.StartedAtUtc)
            .ToList();

        MachineCount = machines.Count;
        PackageCount = packages.Count;
        InstallationCount = machines.Sum(machine => machine.MachinePackages.Count);
        LastSynchronizationText = _allSyncHistories
            .Select(syncHistory => syncHistory.CompletedAtUtc ?? syncHistory.StartedAtUtc)
            .FirstOrDefault() is var lastSynchronization && lastSynchronization != default
                ? lastSynchronization.ToLocalTime().ToString("dd/MM/yyyy HH:mm")
                : "Aucune lecture WAPT";
        LastSuccessfulSyncText = _allSyncHistories
            .Where(syncHistory => syncHistory.Status.Equals("Success", StringComparison.OrdinalIgnoreCase))
            .Select(syncHistory => syncHistory.CompletedAtUtc ?? syncHistory.StartedAtUtc)
            .FirstOrDefault() is var lastSync && lastSync != default
                ? $"Derniere lecture WAPT reussie : {lastSync.ToLocalTime():dd/MM/yyyy HH:mm}"
                : "Aucune lecture WAPT reussie";

        UpdateLatestSynchronizationDetails();

        if (!IsSynchronizationInProgress)
        {
            SynchronizationStatusText = BuildStatusText();
        }

        ApplyFilters();
    }

    [ObservableProperty]
    private int machineCount;

    [ObservableProperty]
    private int packageCount;

    [ObservableProperty]
    private int installationCount;

    [ObservableProperty]
    private string lastSuccessfulSyncText = "Aucune synchronisation reussie";

    [ObservableProperty]
    private string lastSynchronizationText = "Aucune synchronisation";

    [ObservableProperty]
    private string synchronizationStatusText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationStateText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationModeText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationStartedText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationCompletedText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationMachinesText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationPackagesText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationIgnoredElementsText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationAnomaliesText = string.Empty;

    [ObservableProperty]
    private string latestSynchronizationSummaryText = string.Empty;

    [ObservableProperty]
    private string latestTechnicalSummaryText = string.Empty;

    public bool HasLatestTechnicalSummary => !string.IsNullOrWhiteSpace(LatestTechnicalSummaryText);

    [ObservableProperty]
    private string latestDiagnosticCaptionText = string.Empty;

    [ObservableProperty]
    private string synchronizationProgressText = string.Empty;

    [ObservableProperty]
    private int synchronizationProgressPercentage;

    [ObservableProperty]
    private bool isSynchronizationInProgress;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string selectedStatusFilter = string.Empty;

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilters();
    }

    partial void OnSelectedStatusFilterChanged(string value)
    {
        ApplyFilters();
    }

    partial void OnLatestTechnicalSummaryTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasLatestTechnicalSummary));
    }

    partial void OnIsSynchronizationInProgressChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSynchronize));
        OnPropertyChanged(nameof(SynchronizeButtonText));
        OnPropertyChanged(nameof(SynchronizeSampleButtonText));
        OnPropertyChanged(nameof(IsProgressVisible));
        SynchronizeCommand.NotifyCanExecuteChanged();
        SynchronizeSampleCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSynchronize))]
    private async Task SynchronizeAsync()
    {
        await RunSynchronizationAsync(sampleMode: false);
    }

    [RelayCommand(CanExecute = nameof(CanSynchronize))]
    private async Task SynchronizeSampleAsync()
    {
        await RunSynchronizationAsync(sampleMode: true);
    }

    private async Task RunSynchronizationAsync(bool sampleMode)
    {
        IsSynchronizationInProgress = true;
        SynchronizationStatusText = sampleMode
            ? "Chargement d'un echantillon WAPT en cours..."
            : "Mise a jour depuis WAPT en cours...";
        SynchronizationProgressText = sampleMode
            ? "Lecture d'un echantillon recent depuis WAPT..."
            : "Lecture des donnees WAPT...";
        SynchronizationProgressPercentage = 0;

        try
        {
            var progress = new Progress<InventorySynchronizationProgress>(currentProgress =>
            {
                SynchronizationProgressPercentage = currentProgress.Percentage;
                SynchronizationProgressText = currentProgress.Message;
            });

            var synchronizationResult = sampleMode
                ? await _inventorySynchronizationService.SynchronizeSampleAsync(progress)
                : await _inventorySynchronizationService.SynchronizeAsync(progress);
            await _inventoryViewRefreshService.RefreshAsync();
            await InitializeAsync();
            SynchronizationStatusText = BuildSynchronizationResultText(synchronizationResult);
        }
        catch (Exception exception)
        {
            SynchronizationStatusText = sampleMode
                ? "Impossible de charger l'echantillon WAPT."
                : "Impossible de terminer la lecture WAPT.";
            _applicationExceptionHandler.Handle(
                exception,
                sampleMode
                    ? "Impossible de charger l'echantillon WAPT."
                    : "Impossible de terminer la lecture WAPT.");
        }
        finally
        {
            SynchronizationProgressText = string.Empty;
            SynchronizationProgressPercentage = 0;
            IsSynchronizationInProgress = false;
        }
    }

    [RelayCommand]
    private void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(LogsDirectoryPath);

            Process.Start(new ProcessStartInfo
            {
                FileName = LogsDirectoryPath,
                UseShellExecute = true,
            });
        }
        catch (Exception exception)
        {
            _applicationExceptionHandler.Handle(exception, "Impossible d'ouvrir le dossier de logs.");
        }
    }

    private void ApplyFilters()
    {
        var filteredSyncHistories = _allSyncHistories.Where(MatchesSearch).Where(MatchesStatusFilter);

        SyncHistories.Clear();

        foreach (var syncHistory in filteredSyncHistories)
        {
            SyncHistories.Add(syncHistory);
        }

        OnPropertyChanged(nameof(ResultCountText));
    }

    private bool MatchesSearch(SyncHistory syncHistory)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return syncHistory.Status.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || (syncHistory.ErrorMessage?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private bool MatchesStatusFilter(SyncHistory syncHistory)
    {
        return SelectedStatusFilter == StatusFilters[0]
            || syncHistory.Status.Equals(SelectedStatusFilter, StringComparison.OrdinalIgnoreCase);
    }

    private string BuildStatusText()
    {
        var latestSyncHistory = _allSyncHistories.FirstOrDefault();

        if (latestSyncHistory is null)
        {
            return "Aucune lecture WAPT enregistree.";
        }

        var completedAtText = (latestSyncHistory.CompletedAtUtc ?? latestSyncHistory.StartedAtUtc)
            .ToLocalTime()
            .ToString("dd/MM/yyyy HH:mm");

        var isSampleSynchronization = IsSampleSynchronization(latestSyncHistory);

        if (isSampleSynchronization)
        {
            return latestSyncHistory.Status.ToUpperInvariant() switch
            {
                "WARNING" => $"Dernier echantillon WAPT charge avec avertissements le {completedAtText}.",
                "SUCCESS" => $"Dernier echantillon WAPT charge le {completedAtText}.",
                "ERROR" => $"Dernier echantillon WAPT en echec le {completedAtText}.",
                "CANCELLED" => $"Dernier echantillon WAPT annule le {completedAtText}.",
                _ => $"Dernier statut d'echantillon WAPT : {latestSyncHistory.Status} le {completedAtText}.",
            };
        }

        return latestSyncHistory.Status.ToUpperInvariant() switch
        {
            "WARNING" => $"Derniere lecture WAPT partielle le {completedAtText}.",
            "SUCCESS" => $"Derniere lecture WAPT reussie le {completedAtText}.",
            "ERROR" => $"Derniere lecture WAPT en echec le {completedAtText}.",
            "CANCELLED" => $"Derniere lecture WAPT annulee le {completedAtText}.",
            _ => $"Dernier statut de lecture : {latestSyncHistory.Status} le {completedAtText}.",
        };
    }

    private void UpdateLatestSynchronizationDetails()
    {
        var latestSyncHistory = _allSyncHistories.FirstOrDefault();

        if (latestSyncHistory is null)
        {
            LatestSynchronizationStateText = "Aucune lecture WAPT";
            LatestSynchronizationModeText = "-";
            LatestSynchronizationStartedText = "-";
            LatestSynchronizationCompletedText = "-";
            LatestSynchronizationMachinesText = "-";
            LatestSynchronizationPackagesText = "-";
            LatestSynchronizationIgnoredElementsText = "-";
            LatestSynchronizationAnomaliesText = "-";
            LatestSynchronizationSummaryText = "Aucune lecture WAPT enregistree.";
            LatestTechnicalSummaryText = string.Empty;
            LatestDiagnosticCaptionText = string.Empty;
            return;
        }

        LatestSynchronizationStateText = MapSynchronizationState(latestSyncHistory.Status, IsSampleSynchronization(latestSyncHistory));
        LatestSynchronizationModeText = IsSampleSynchronization(latestSyncHistory)
            ? "Echantillon WAPT (10 machines max)"
            : "Parc complet";
        LatestSynchronizationStartedText = latestSyncHistory.StartedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        LatestSynchronizationCompletedText = latestSyncHistory.CompletedAtUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "-";
        LatestSynchronizationMachinesText = latestSyncHistory.MachinesProcessedCount.ToString();
        LatestSynchronizationPackagesText = latestSyncHistory.PackagesProcessedCount.ToString();
        LatestSynchronizationIgnoredElementsText = latestSyncHistory.IgnoredElementsCount.ToString();
        LatestSynchronizationAnomaliesText = latestSyncHistory.AnomaliesCount.ToString();
        LatestSynchronizationSummaryText = BuildLatestSynchronizationSummary(latestSyncHistory);
        LatestTechnicalSummaryText = WaptBridgeUserDiagnosticMessageBuilder.BuildHistoryMessage(
            latestSyncHistory.Status,
            latestSyncHistory.ErrorMessage,
            latestSyncHistory.IgnoredElementsCount,
            latestSyncHistory.AnomaliesCount) ?? string.Empty;
        LatestDiagnosticCaptionText = BuildLatestDiagnosticCaption(latestSyncHistory.Status);
    }

    private static string MapSynchronizationState(string status, bool isSampleSynchronization)
    {
        if (isSampleSynchronization)
        {
            return status.ToUpperInvariant() switch
            {
                "SUCCESS" => "Echantillon charge",
                "WARNING" => "Echantillon partiel",
                "ERROR" => "Echantillon en echec",
                "CANCELLED" => "Echantillon annule",
                _ => status,
            };
        }

        return status.ToUpperInvariant() switch
        {
            "SUCCESS" => "Lecture complete",
            "WARNING" => "Lecture partielle",
            "ERROR" => "Lecture en echec",
            "CANCELLED" => "Lecture annulee",
            _ => status,
        };
    }

    private static string BuildLatestSynchronizationSummary(SyncHistory syncHistory)
    {
        if (IsSampleSynchronization(syncHistory) && !string.IsNullOrWhiteSpace(syncHistory.ErrorMessage))
        {
            return syncHistory.ErrorMessage;
        }

        return syncHistory.Status.ToUpperInvariant() switch
        {
            "SUCCESS" => "Les donnees du serveur WAPT ont ete lues avec succes et le cache local a ete mis a jour.",
            "WARNING" => "Les donnees du serveur WAPT ont ete lues, mais certaines lignes ont ete ignorees ou ajustees avant mise a jour du cache local.",
            "ERROR" => "La lecture du serveur WAPT n'a pas abouti. Le cache local n'a pas ete modifie.",
            "CANCELLED" => "La lecture du serveur WAPT a ete annulee avant la fin du traitement.",
            _ => $"Dernier statut de lecture enregistre : {syncHistory.Status}.",
        };
    }

    private static string BuildLatestDiagnosticCaption(string status)
    {
        return status.ToUpperInvariant() switch
        {
            "WARNING" => "Avertissement principal",
            "ERROR" => "Cause probable",
            "CANCELLED" => "Information",
            _ => string.Empty,
        };
    }

    private static string BuildSynchronizationResultText(InventorySynchronizationResult synchronizationResult)
    {
        return synchronizationResult.Message;
    }

    private static bool IsSampleSynchronization(SyncHistory syncHistory)
    {
        return !string.IsNullOrWhiteSpace(syncHistory.ErrorMessage)
            && syncHistory.ErrorMessage.StartsWith(SampleSummaryPrefix, StringComparison.OrdinalIgnoreCase);
    }
}