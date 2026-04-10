using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WaptInventory.Core.Services;
using WaptInventory.Desktop.Models;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class PackagesViewModel : ViewModelBase
{
    private readonly IInventoryDataService _inventoryDataService;
    private readonly NavigationService _navigationService;
    private List<PackageListItem> _allPackages = new();

    public PackagesViewModel(IInventoryDataService inventoryDataService, NavigationService navigationService)
    {
        _inventoryDataService = inventoryDataService ?? throw new ArgumentNullException(nameof(inventoryDataService));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        PackageFilters = new[]
        {
            "Tous les packages",
            "Avec version depot",
            "Presence recente",
        };

        SortOptions = new[]
        {
            "Nom (A-Z)",
            "Nom (Z-A)",
            "Machines",
            "Derniere presence",
        };

        Packages = new ObservableCollection<PackageListItem>();
        SelectedPackageFilter = PackageFilters[0];
        SelectedSortOption = SortOptions[0];
    }

    public string Title => "Packages";

    public string Description => "Consultez uniquement les packages cd48 conserves dans le cache local apres la derniere lecture WAPT.";

    public IReadOnlyList<string> PackageFilters { get; }

    public IReadOnlyList<string> SortOptions { get; }

    public ObservableCollection<PackageListItem> Packages { get; }

    public string ResultCountText => Packages.Count switch
    {
        0 => "Aucun package",
        1 => "1 package",
        _ => $"{Packages.Count} packages",
    };

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var packages = await _inventoryDataService.GetPackageOverviewsAsync(cancellationToken);

        _allPackages = packages
            .Select(package => new PackageListItem
            {
                PackageId = package.PackageId,
                Name = package.Name,
                Identifier = package.Identifier,
                RepositoryVersion = package.RepositoryVersion,
                MachineCount = package.MachineCount,
                LastPresenceAtUtc = package.LastPresenceAtUtc,
            })
            .ToList();

        ApplyFilters();
    }

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string selectedPackageFilter = string.Empty;

    [ObservableProperty]
    private string selectedSortOption = string.Empty;

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilters();
    }

    partial void OnSelectedPackageFilterChanged(string value)
    {
        ApplyFilters();
    }

    partial void OnSelectedSortOptionChanged(string value)
    {
        ApplyFilters();
    }

    [RelayCommand]
    private async Task OpenDetailsAsync(PackageListItem? package)
    {
        if (package is null)
        {
            return;
        }

        var packageDetailsViewModel = new PackageDetailsViewModel(package.PackageId, _inventoryDataService, _navigationService);
        await packageDetailsViewModel.InitializeAsync();
        _navigationService.Show(packageDetailsViewModel);
    }

    private void ApplyFilters()
    {
        var recentThreshold = DateTimeOffset.UtcNow.AddDays(-7);
        IEnumerable<PackageListItem> filteredPackages = _allPackages
            .Where(package => MatchesSearch(package))
            .Where(package => SelectedPackageFilter switch
            {
                "Avec version depot" => !string.IsNullOrWhiteSpace(package.RepositoryVersion),
                "Presence recente" => package.LastPresenceAtUtc is not null && package.LastPresenceAtUtc >= recentThreshold,
                _ => true,
            });

        filteredPackages = SelectedSortOption switch
        {
            "Nom (Z-A)" => filteredPackages.OrderByDescending(package => package.Name),
            "Machines" => filteredPackages.OrderByDescending(package => package.MachineCount).ThenBy(package => package.Name),
            "Derniere presence" => filteredPackages.OrderByDescending(package => package.LastPresenceAtUtc ?? DateTimeOffset.MinValue).ThenBy(package => package.Name),
            _ => filteredPackages.OrderBy(package => package.Name),
        };

        Packages.Clear();

        foreach (var package in filteredPackages)
        {
            Packages.Add(package);
        }

        OnPropertyChanged(nameof(ResultCountText));
    }

    private bool MatchesSearch(PackageListItem package)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return package.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || package.Identifier.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolvePackageName(string? displayName, string identifier)
    {
        return string.IsNullOrWhiteSpace(displayName) ? identifier : displayName;
    }
}