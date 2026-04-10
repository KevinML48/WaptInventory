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
    private const string MachinesOnlySummaryPrefix = "Machines WAPT chargees";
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

    public string Description => "Consultez toutes les machines lues depuis WAPT et les packages cd48 conserves dans le cache local apres chaque synchronisation.";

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

    public string SynchronizeMachinesOnlyButtonText => IsSynchronizationInProgress ? "Chargement machines..." : "Charger les machines seules";

    public string SynchronizeSampleButtonText => IsSynchronizationInProgress ? "Chargement echantillon..." : "Charger un echantillon WAPT";

    public bool IsProgressVisible => IsSynchronizationInProgress;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var summaryTask = _inventoryDataService.GetDashboardSummaryAsync(cancellationToken);
        var syncHistoriesTask = _inventoryDataService.GetSyncHistoriesAsync(cancellationToken);

        await Task.WhenAll(summaryTask, syncHistoriesTask);

        var summary = await summaryTask;
        _allSyncHistories = (await syncHistoriesTask)
            .OrderByDescending(syncHistory => syncHistory.StartedAtUtc)
            .ToList();

        MachineCount = summary.MachineCount;
        PackageCount = summary.PackageCount;
        InstallationCount = summary.InstallationCount;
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
        OnPropertyChanged(nameof(SynchronizeMachinesOnlyButtonText));
        OnPropertyChanged(nameof(SynchronizeSampleButtonText));
        OnPropertyChanged(nameof(IsProgressVisible));
        SynchronizeCommand.NotifyCanExecuteChanged();
        SynchronizeMachinesOnlyCommand.NotifyCanExecuteChanged();
        SynchronizeSampleCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSynchronize))]
    private async Task SynchronizeAsync()
    {
        await RunSynchronizationAsync(SynchronizationRequestMode.Standard);
    }

    [RelayCommand(CanExecute = nameof(CanSynchronize))]
    private async Task SynchronizeMachinesOnlyAsync()
    {
        await RunSynchronizationAsync(SynchronizationRequestMode.MachinesOnly);
    }

    [RelayCommand(CanExecute = nameof(CanSynchronize))]
    private async Task SynchronizeSampleAsync()
    {
        await RunSynchronizationAsync(SynchronizationRequestMode.Sample);
    }

    private async Task RunSynchronizationAsync(SynchronizationRequestMode synchronizationMode)
    {
        IsSynchronizationInProgress = true;
        SynchronizationStatusText = synchronizationMode switch
        {
            SynchronizationRequestMode.Standard => "Mise a jour WAPT en cours...",
            SynchronizationRequestMode.MachinesOnly => "Chargement de toutes les machines WAPT en cours...",
            SynchronizationRequestMode.Sample => "Chargement d'un echantillon WAPT en cours...",
            _ => "Mise a jour WAPT en cours...",
        };
        SynchronizationProgressText = synchronizationMode switch
        {
            SynchronizationRequestMode.Standard => "Lecture des machines et des packages cd48 depuis WAPT...",
            SynchronizationRequestMode.MachinesOnly => "Lecture de toutes les machines depuis WAPT...",
            SynchronizationRequestMode.Sample => "Lecture d'un echantillon recent et des packages cd48 depuis WAPT...",
            _ => "Lecture des donnees WAPT...",
        };
        SynchronizationProgressPercentage = 0;

        try
        {
            var progress = new Progress<InventorySynchronizationProgress>(currentProgress =>
            {
                SynchronizationProgressPercentage = currentProgress.Percentage;
                SynchronizationProgressText = currentProgress.Message;
            });

            var synchronizationResult = synchronizationMode switch
            {
                SynchronizationRequestMode.Standard => await _inventorySynchronizationService.SynchronizeAsync(progress),
                SynchronizationRequestMode.MachinesOnly => await _inventorySynchronizationService.SynchronizeMachinesOnlyAsync(progress),
                SynchronizationRequestMode.Sample => await _inventorySynchronizationService.SynchronizeSampleAsync(progress),
                _ => await _inventorySynchronizationService.SynchronizeAsync(progress),
            };
            await _inventoryViewRefreshService.RefreshAsync();
            await InitializeAsync();
            SynchronizationStatusText = BuildSynchronizationResultText(synchronizationResult);
        }
        catch (Exception exception)
        {
            var failureMessage = synchronizationMode switch
            {
                SynchronizationRequestMode.Standard => "Impossible de terminer la lecture WAPT.",
                SynchronizationRequestMode.MachinesOnly => "Impossible de charger les machines WAPT.",
                SynchronizationRequestMode.Sample => "Impossible de charger l'echantillon WAPT.",
                _ => "Impossible de terminer la lecture WAPT.",
            };

            SynchronizationStatusText = failureMessage;
            _applicationExceptionHandler.Handle(
                exception,
                failureMessage);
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

        var displayMode = ResolveSynchronizationDisplayMode(latestSyncHistory);

        if (displayMode == SynchronizationDisplayMode.Sample)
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

        if (displayMode == SynchronizationDisplayMode.MachinesOnly)
        {
            return latestSyncHistory.Status.ToUpperInvariant() switch
            {
                "WARNING" => $"Derniere lecture machines WAPT chargee avec avertissements le {completedAtText}.",
                "SUCCESS" => $"Derniere lecture machines WAPT chargee le {completedAtText}.",
                "ERROR" => $"Derniere lecture machines WAPT en echec le {completedAtText}.",
                "CANCELLED" => $"Derniere lecture machines WAPT annulee le {completedAtText}.",
                _ => $"Dernier statut de lecture machines WAPT : {latestSyncHistory.Status} le {completedAtText}.",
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

        var displayMode = ResolveSynchronizationDisplayMode(latestSyncHistory);

        LatestSynchronizationStateText = MapSynchronizationState(latestSyncHistory.Status, displayMode);
        LatestSynchronizationModeText = displayMode switch
        {
            SynchronizationDisplayMode.Sample => "Echantillon WAPT (10 machines max, packages cd48)",
            SynchronizationDisplayMode.MachinesOnly => "Parc complet, machines seules",
            _ => "Parc complet et packages cd48",
        };
        LatestSynchronizationStartedText = latestSyncHistory.StartedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        LatestSynchronizationCompletedText = latestSyncHistory.CompletedAtUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "-";
        LatestSynchronizationMachinesText = latestSyncHistory.MachinesProcessedCount.ToString();
        LatestSynchronizationPackagesText = latestSyncHistory.PackagesProcessedCount.ToString();
        LatestSynchronizationIgnoredElementsText = latestSyncHistory.IgnoredElementsCount.ToString();
        LatestSynchronizationAnomaliesText = latestSyncHistory.AnomaliesCount.ToString();
        LatestSynchronizationSummaryText = BuildLatestSynchronizationSummary(latestSyncHistory, displayMode);
        LatestTechnicalSummaryText = latestSyncHistory.Status.Equals(SuccessStatus, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : WaptBridgeUserDiagnosticMessageBuilder.BuildHistoryMessage(
                latestSyncHistory.Status,
                latestSyncHistory.ErrorMessage,
                latestSyncHistory.IgnoredElementsCount,
                latestSyncHistory.AnomaliesCount) ?? string.Empty;
        LatestDiagnosticCaptionText = BuildLatestDiagnosticCaption(latestSyncHistory.Status);
    }

    private static string MapSynchronizationState(string status, SynchronizationDisplayMode displayMode)
    {
        if (displayMode == SynchronizationDisplayMode.Sample)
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

        if (displayMode == SynchronizationDisplayMode.MachinesOnly)
        {
            return status.ToUpperInvariant() switch
            {
                "SUCCESS" => "Machines chargees",
                "WARNING" => "Machines chargees partiellement",
                "ERROR" => "Lecture machines en echec",
                "CANCELLED" => "Lecture machines annulee",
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

    private static string BuildLatestSynchronizationSummary(SyncHistory syncHistory, SynchronizationDisplayMode displayMode)
    {
        if (displayMode is SynchronizationDisplayMode.Sample or SynchronizationDisplayMode.MachinesOnly)
        {
            if (!string.IsNullOrWhiteSpace(syncHistory.ErrorMessage))
            {
                return syncHistory.ErrorMessage;
            }
        }

        if (displayMode == SynchronizationDisplayMode.MachinesOnly)
        {
            return syncHistory.Status.ToUpperInvariant() switch
            {
                "SUCCESS" => "Toutes les machines WAPT ont ete lues et le cache local a ete mis a jour sans packages.",
                "WARNING" => "Toutes les machines WAPT ont ete lues, mais certaines lignes ont ete ignorees ou ajustees avant mise a jour du cache local.",
                "ERROR" => "La lecture des machines WAPT n'a pas abouti. Le cache local n'a pas ete modifie.",
                "CANCELLED" => "La lecture des machines WAPT a ete annulee avant la fin du traitement.",
                _ => $"Dernier statut de lecture machines enregistre : {syncHistory.Status}.",
            };
        }

        return syncHistory.Status.ToUpperInvariant() switch
        {
            "SUCCESS" => "Les donnees du serveur WAPT ont ete lues avec succes et le cache local a ete mis a jour avec toutes les machines et les packages cd48.",
            "WARNING" => "Les donnees du serveur WAPT ont ete lues, mais certaines lignes ont ete ignorees ou ajustees avant mise a jour du cache local avec les packages cd48 valides.",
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

    private static SynchronizationDisplayMode ResolveSynchronizationDisplayMode(SyncHistory syncHistory)
    {
        if (!string.IsNullOrWhiteSpace(syncHistory.ErrorMessage))
        {
            if (syncHistory.ErrorMessage.StartsWith(SampleSummaryPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return SynchronizationDisplayMode.Sample;
            }

            if (syncHistory.ErrorMessage.StartsWith(MachinesOnlySummaryPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return SynchronizationDisplayMode.MachinesOnly;
            }
        }

        return SynchronizationDisplayMode.Standard;
    }

    private enum SynchronizationRequestMode
    {
        Standard,
        MachinesOnly,
        Sample,
    }

    private enum SynchronizationDisplayMode
    {
        Standard,
        MachinesOnly,
        Sample,
    }
}