using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WaptInventory.Core.Services;
using WaptInventory.Desktop.Models;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class PackageDetailsViewModel : ViewModelBase
{
    private readonly Guid _packageId;
    private readonly IInventoryDataService _inventoryDataService;
    private readonly NavigationService _navigationService;
    private List<PackageMachineItem> _allMachinePackages = new();

    public PackageDetailsViewModel(Guid packageId, IInventoryDataService inventoryDataService, NavigationService navigationService)
    {
        if (packageId == Guid.Empty)
        {
            throw new ArgumentException("Package id must not be empty.", nameof(packageId));
        }

        _packageId = packageId;
        _inventoryDataService = inventoryDataService ?? throw new ArgumentNullException(nameof(inventoryDataService));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        MachineFilters = new[]
        {
            "Toutes les machines",
            "Presence recente",
        };

        SortOptions = new[]
        {
            "Nom (A-Z)",
            "Nom (Z-A)",
            "Version installee",
            "Derniere remontee",
        };

        MachinePackages = new ObservableCollection<PackageMachineItem>();
        SelectedMachineFilter = MachineFilters[0];
        SelectedSortOption = SortOptions[0];
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var package = await _inventoryDataService.GetPackageAsync(_packageId, cancellationToken);

        if (package is null)
        {
            Title = "Package absent du cache local";
            PackageIdentifier = string.Empty;
            Description = "Le package demande n'est plus disponible dans le cache local issu de la derniere lecture WAPT.";
            RepositoryVersionDisplay = "-";
            LastSeenText = "Aucune lecture WAPT";
            _allMachinePackages = new List<PackageMachineItem>();
            ApplyFilters();
            return;
        }

        Title = ResolvePackageName(package.DisplayName, package.Identifier);
        PackageIdentifier = package.Identifier;
        Description = string.IsNullOrWhiteSpace(package.Description) ? "Aucune description disponible." : package.Description;
        RepositoryVersionDisplay = string.IsNullOrWhiteSpace(package.RepositoryVersion) ? "-" : package.RepositoryVersion;
        LastSeenText = package.LastSeenAtUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "Aucune lecture WAPT";

        _allMachinePackages = package.MachinePackages
            .Select(machinePackage => new PackageMachineItem
            {
                MachineId = machinePackage.MachineId,
                MachineName = machinePackage.Machine.Hostname,
                InstalledVersion = machinePackage.InstalledVersion,
                LastReportedAtUtc = machinePackage.LastReportedAtUtc,
            })
            .ToList();

        ApplyFilters();
    }

    public IReadOnlyList<string> MachineFilters { get; }

    public IReadOnlyList<string> SortOptions { get; }

    public ObservableCollection<PackageMachineItem> MachinePackages { get; }

    public string ResultCountText => MachinePackages.Count switch
    {
        0 => "Aucune machine",
        1 => "1 machine",
        _ => $"{MachinePackages.Count} machines",
    };

    [ObservableProperty]
    private string title = "Package";

    [ObservableProperty]
    private string packageIdentifier = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private string repositoryVersionDisplay = "-";

    [ObservableProperty]
    private string lastSeenText = "Inconnue";

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string selectedMachineFilter = string.Empty;

    [ObservableProperty]
    private string selectedSortOption = string.Empty;

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilters();
    }

    partial void OnSelectedMachineFilterChanged(string value)
    {
        ApplyFilters();
    }

    partial void OnSelectedSortOptionChanged(string value)
    {
        ApplyFilters();
    }

    [RelayCommand]
    private void Back()
    {
        _navigationService.Navigate(MainWindowViewModel.PackagesViewKey);
    }

    private void ApplyFilters()
    {
        var recentThreshold = DateTimeOffset.UtcNow.AddDays(-7);
        IEnumerable<PackageMachineItem> filteredMachinePackages = _allMachinePackages
            .Where(machinePackage => MatchesSearch(machinePackage))
            .Where(machinePackage => SelectedMachineFilter switch
            {
                "Presence recente" => machinePackage.LastReportedAtUtc >= recentThreshold,
                _ => true,
            });

        filteredMachinePackages = SelectedSortOption switch
        {
            "Nom (Z-A)" => filteredMachinePackages.OrderByDescending(machinePackage => machinePackage.MachineName),
            "Version installee" => filteredMachinePackages.OrderBy(machinePackage => machinePackage.InstalledVersion).ThenBy(machinePackage => machinePackage.MachineName),
            "Derniere remontee" => filteredMachinePackages.OrderByDescending(machinePackage => machinePackage.LastReportedAtUtc).ThenBy(machinePackage => machinePackage.MachineName),
            _ => filteredMachinePackages.OrderBy(machinePackage => machinePackage.MachineName),
        };

        MachinePackages.Clear();

        foreach (var machinePackage in filteredMachinePackages)
        {
            MachinePackages.Add(machinePackage);
        }

        OnPropertyChanged(nameof(ResultCountText));
    }

    private bool MatchesSearch(PackageMachineItem machinePackage)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return machinePackage.MachineName.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolvePackageName(string? displayName, string identifier)
    {
        return string.IsNullOrWhiteSpace(displayName) ? identifier : displayName;
    }
}