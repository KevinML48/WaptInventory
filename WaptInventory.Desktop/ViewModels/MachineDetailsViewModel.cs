using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WaptInventory.Core.Services;
using WaptInventory.Desktop.Models;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class MachineDetailsViewModel : ViewModelBase
{
    private readonly Guid _machineId;
    private readonly IInventoryDataService _inventoryDataService;
    private readonly NavigationService _navigationService;
    private List<MachinePackageItem> _allMachinePackages = new();

    public MachineDetailsViewModel(Guid machineId, IInventoryDataService inventoryDataService, NavigationService navigationService)
    {
        if (machineId == Guid.Empty)
        {
            throw new ArgumentException("Machine id must not be empty.", nameof(machineId));
        }

        _machineId = machineId;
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
            "Version installee",
            "Derniere remontee",
        };

        MachinePackages = new ObservableCollection<MachinePackageItem>();
        SelectedPackageFilter = PackageFilters[0];
        SelectedSortOption = SortOptions[0];
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var machine = await _inventoryDataService.GetMachineAsync(_machineId, cancellationToken);

        if (machine is null)
        {
            Title = "Machine absente du cache local";
            FullyQualifiedDomainName = string.Empty;
            OperatingSystem = "Non renseigne";
            IpAddress = "Non renseignee";
            Site = "Non renseigne";
            OrganizationalUnit = "Non classe";
            DirectoryDistinguishedName = "Non renseigne";
            Status = "Non renseigne";
            LastSeenText = "Aucune lecture WAPT";
            _allMachinePackages = new List<MachinePackageItem>();
            ApplyFilters();
            return;
        }

        Title = machine.Hostname;
        FullyQualifiedDomainName = machine.FullyQualifiedDomainName ?? "Non renseigne";
        OperatingSystem = machine.OperatingSystem ?? "Non renseigne";
        IpAddress = machine.IpAddress ?? "Non renseignee";
        Site = machine.Site ?? "Non renseigne";
        OrganizationalUnit = string.IsNullOrWhiteSpace(machine.OrganizationalUnit)
            ? OrganizationalUnitPathFormatter.BuildDisplayPath(null, machine.DirectoryDistinguishedName)
            : OrganizationalUnitPathFormatter.BuildDisplayPath(machine.OrganizationalUnit, machine.DirectoryDistinguishedName);
        DirectoryDistinguishedName = machine.DirectoryDistinguishedName ?? "Non renseigne";
        Status = machine.Status ?? "Non renseigne";
        LastSeenText = machine.LastSeenAtUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "Aucune lecture WAPT";

        _allMachinePackages = machine.MachinePackages
            .Select(machinePackage => new MachinePackageItem
            {
                PackageId = machinePackage.PackageId,
                PackageName = ResolvePackageName(machinePackage.Package.DisplayName, machinePackage.Package.Identifier),
                Identifier = machinePackage.Package.Identifier,
                RepositoryVersion = machinePackage.Package.RepositoryVersion,
                InstalledVersion = machinePackage.InstalledVersion,
                LastReportedAtUtc = machinePackage.LastReportedAtUtc,
            })
            .ToList();

        ApplyFilters();
    }

    public IReadOnlyList<string> PackageFilters { get; }

    public IReadOnlyList<string> SortOptions { get; }

    public ObservableCollection<MachinePackageItem> MachinePackages { get; }

    public string ResultCountText => MachinePackages.Count switch
    {
        0 => "Aucun package",
        1 => "1 package",
        _ => $"{MachinePackages.Count} packages",
    };

    [ObservableProperty]
    private string title = "Machine";

    [ObservableProperty]
    private string fullyQualifiedDomainName = string.Empty;

    [ObservableProperty]
    private string operatingSystem = "Non renseigne";

    [ObservableProperty]
    private string ipAddress = "Non renseignee";

    [ObservableProperty]
    private string site = "Non renseigne";

    [ObservableProperty]
    private string organizationalUnit = "Non classe";

    [ObservableProperty]
    private string directoryDistinguishedName = "Non renseigne";

    [ObservableProperty]
    private string status = "Non renseigne";

    [ObservableProperty]
    private string lastSeenText = "Inconnue";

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
    private void Back()
    {
        _navigationService.Navigate(MainWindowViewModel.MachinesViewKey);
    }

    private void ApplyFilters()
    {
        var recentThreshold = DateTimeOffset.UtcNow.AddDays(-7);
        IEnumerable<MachinePackageItem> filteredMachinePackages = _allMachinePackages
            .Where(machinePackage => MatchesSearch(machinePackage))
            .Where(machinePackage => SelectedPackageFilter switch
            {
                "Avec version depot" => !string.IsNullOrWhiteSpace(machinePackage.RepositoryVersion),
                "Presence recente" => machinePackage.LastReportedAtUtc >= recentThreshold,
                _ => true,
            });

        filteredMachinePackages = SelectedSortOption switch
        {
            "Nom (Z-A)" => filteredMachinePackages.OrderByDescending(machinePackage => machinePackage.PackageName),
            "Version installee" => filteredMachinePackages.OrderBy(machinePackage => machinePackage.InstalledVersion).ThenBy(machinePackage => machinePackage.PackageName),
            "Derniere remontee" => filteredMachinePackages.OrderByDescending(machinePackage => machinePackage.LastReportedAtUtc).ThenBy(machinePackage => machinePackage.PackageName),
            _ => filteredMachinePackages.OrderBy(machinePackage => machinePackage.PackageName),
        };

        MachinePackages.Clear();

        foreach (var machinePackage in filteredMachinePackages)
        {
            MachinePackages.Add(machinePackage);
        }

        OnPropertyChanged(nameof(ResultCountText));
    }

    private bool MatchesSearch(MachinePackageItem machinePackage)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return machinePackage.PackageName.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || machinePackage.Identifier.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolvePackageName(string? displayName, string identifier)
    {
        return string.IsNullOrWhiteSpace(displayName) ? identifier : displayName;
    }
}