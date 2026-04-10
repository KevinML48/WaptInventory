using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WaptInventory.Core.Models;
using WaptInventory.Core.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class ActivityViewModel : ViewModelBase
{
    private const string MachinesOnlySummaryPrefix = "Machines WAPT chargees";
    private const string SampleSummaryPrefix = "Echantillon WAPT charge";
    private readonly IInventoryDataService _inventoryDataService;
    private List<SynchronizationActivityItem> _allActivities = new();

    public ActivityViewModel(IInventoryDataService inventoryDataService)
    {
        _inventoryDataService = inventoryDataService ?? throw new ArgumentNullException(nameof(inventoryDataService));

        StatusFilters = new[]
        {
            "Tous les statuts",
            "Success",
            "Warning",
            "Error",
            "Cancelled",
        };

        ActivityItems = new ObservableCollection<SynchronizationActivityItem>();
        SelectedStatusFilter = StatusFilters[0];
    }

    public string Title => "Activite et synchronisations";

    public string Description => "Consultez l'historique complet des lectures WAPT, le mode lance, les volumes traites et les diagnostics a investiguer.";

    public IReadOnlyList<string> StatusFilters { get; }

    public ObservableCollection<SynchronizationActivityItem> ActivityItems { get; }

    public string ResultCountText => ActivityItems.Count switch
    {
        0 => "Aucune lecture",
        1 => "1 lecture visible",
        _ => $"{ActivityItems.Count} lectures visibles",
    };

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var syncHistories = await _inventoryDataService.GetSyncHistoriesAsync(cancellationToken);

        _allActivities = syncHistories
            .OrderByDescending(syncHistory => syncHistory.StartedAtUtc)
            .Select(MapActivity)
            .ToList();

        HistoryCount = _allActivities.Count;
        HistoriesWithIssuesCount = _allActivities.Count(activity => !activity.Status.Equals("Success", StringComparison.OrdinalIgnoreCase));
        HistoriesWithAnomaliesCount = _allActivities.Count(activity => activity.AnomaliesCount > 0 || activity.IgnoredElementsCount > 0);

        var latestActivity = _allActivities.FirstOrDefault();
        LatestActivityStateText = latestActivity?.StateText ?? "Aucune lecture WAPT";
        LatestActivitySummaryText = latestActivity?.Summary ?? "Aucune lecture WAPT enregistree.";
        LatestModeText = latestActivity?.Mode ?? "-";
        LatestCompletedText = latestActivity?.CompletedAtLocal?.ToString("dd/MM/yyyy HH:mm") ?? "-";

        var latestSuccess = _allActivities.FirstOrDefault(activity => activity.Status.Equals("Success", StringComparison.OrdinalIgnoreCase));
        LastSuccessText = latestSuccess is null
            ? "Aucune lecture WAPT reussie"
            : $"Derniere lecture reussie le {latestSuccess.CompletedAtLocal?.ToString("dd/MM/yyyy HH:mm") ?? latestSuccess.StartedAtLocal.ToString("dd/MM/yyyy HH:mm")}";

        ApplyFilters();
    }

    [ObservableProperty]
    private int historyCount;

    [ObservableProperty]
    private int historiesWithIssuesCount;

    [ObservableProperty]
    private int historiesWithAnomaliesCount;

    [ObservableProperty]
    private string latestActivityStateText = "Aucune lecture WAPT";

    [ObservableProperty]
    private string latestActivitySummaryText = "Aucune lecture WAPT enregistree.";

    [ObservableProperty]
    private string latestModeText = "-";

    [ObservableProperty]
    private string latestCompletedText = "-";

    [ObservableProperty]
    private string lastSuccessText = "Aucune lecture WAPT reussie";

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

    private void ApplyFilters()
    {
        var filteredActivities = _allActivities
            .Where(MatchesSearch)
            .Where(MatchesStatusFilter);

        ActivityItems.Clear();

        foreach (var activity in filteredActivities)
        {
            ActivityItems.Add(activity);
        }

        OnPropertyChanged(nameof(ResultCountText));
    }

    private bool MatchesSearch(SynchronizationActivityItem activity)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return activity.Status.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || activity.StateText.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || activity.Mode.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || activity.Summary.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || activity.ErrorMessage.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private bool MatchesStatusFilter(SynchronizationActivityItem activity)
    {
        return SelectedStatusFilter == StatusFilters[0]
            || activity.Status.Equals(SelectedStatusFilter, StringComparison.OrdinalIgnoreCase);
    }

    private static SynchronizationActivityItem MapActivity(SyncHistory syncHistory)
    {
        var displayMode = ResolveSynchronizationDisplayMode(syncHistory);

        return new SynchronizationActivityItem
        {
            Status = syncHistory.Status,
            StateText = MapSynchronizationState(syncHistory.Status, displayMode),
            Mode = displayMode switch
            {
                SynchronizationDisplayMode.Sample => "Echantillon WAPT",
                SynchronizationDisplayMode.MachinesOnly => "Machines seules",
                _ => "Parc complet + paquets cd48",
            },
            StartedAtLocal = syncHistory.StartedAtUtc.ToLocalTime(),
            CompletedAtLocal = syncHistory.CompletedAtUtc?.ToLocalTime(),
            MachinesProcessedCount = syncHistory.MachinesProcessedCount,
            PackagesProcessedCount = syncHistory.PackagesProcessedCount,
            IgnoredElementsCount = syncHistory.IgnoredElementsCount,
            AnomaliesCount = syncHistory.AnomaliesCount,
            Summary = BuildSynchronizationSummary(syncHistory, displayMode),
            ErrorMessage = syncHistory.ErrorMessage ?? string.Empty,
        };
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

    private static string BuildSynchronizationSummary(SyncHistory syncHistory, SynchronizationDisplayMode displayMode)
    {
        if (displayMode is SynchronizationDisplayMode.Sample or SynchronizationDisplayMode.MachinesOnly
            && !string.IsNullOrWhiteSpace(syncHistory.ErrorMessage))
        {
            return syncHistory.ErrorMessage;
        }

        if (displayMode == SynchronizationDisplayMode.MachinesOnly)
        {
            return syncHistory.Status.ToUpperInvariant() switch
            {
                "SUCCESS" => "Toutes les machines WAPT ont ete relues et le cache local a ete mis a jour sans lecture de paquets.",
                "WARNING" => "Les machines WAPT ont ete relues, avec quelques lignes ignorees ou ajustees pendant l'import local.",
                "ERROR" => "La lecture des machines WAPT n'a pas abouti et le cache local n'a pas ete actualise.",
                "CANCELLED" => "La lecture des machines WAPT a ete arretee avant la fin du traitement.",
                _ => $"Statut de lecture machines : {syncHistory.Status}.",
            };
        }

        return syncHistory.Status.ToUpperInvariant() switch
        {
            "SUCCESS" => "Le parc et les paquets cd48 ont ete relus puis consolides dans le cache local.",
            "WARNING" => "La lecture WAPT a abouti avec ajustements ou elements ignores avant consolidation locale.",
            "ERROR" => "La lecture WAPT n'a pas abouti. Le cache local n'a pas ete modifie.",
            "CANCELLED" => "La lecture WAPT a ete annulee avant la fin du traitement.",
            _ => $"Statut de lecture : {syncHistory.Status}.",
        };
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

    public sealed class SynchronizationActivityItem
    {
        public string Status { get; init; } = string.Empty;

        public string StateText { get; init; } = string.Empty;

        public string Mode { get; init; } = string.Empty;

        public DateTimeOffset StartedAtLocal { get; init; }

        public DateTimeOffset? CompletedAtLocal { get; init; }

        public int MachinesProcessedCount { get; init; }

        public int PackagesProcessedCount { get; init; }

        public int IgnoredElementsCount { get; init; }

        public int AnomaliesCount { get; init; }

        public string Summary { get; init; } = string.Empty;

        public string ErrorMessage { get; init; } = string.Empty;
    }

    private enum SynchronizationDisplayMode
    {
        Standard,
        MachinesOnly,
        Sample,
    }
}