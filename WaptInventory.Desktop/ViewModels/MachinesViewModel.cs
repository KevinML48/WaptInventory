using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WaptInventory.Core.Services;
using WaptInventory.Desktop.Models;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class MachinesViewModel : ViewModelBase
{
    private readonly IInventoryDataService _inventoryDataService;
    private readonly NavigationService _navigationService;
    private List<MachineListItem> _allMachines = new();

    public MachinesViewModel(IInventoryDataService inventoryDataService, NavigationService navigationService)
    {
        _inventoryDataService = inventoryDataService ?? throw new ArgumentNullException(nameof(inventoryDataService));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));

        MachineFilters = new[]
        {
            "Toutes les machines",
            "Contact recent",
            "Avec packages cd48",
        };

        SortOptions = new[]
        {
            "OU puis nom",
            "Nom (A-Z)",
            "Nom (Z-A)",
            "Dernier contact",
            "Nombre de paquets cd48",
        };

        Machines = new ObservableCollection<MachineListItem>();
        MachinesView = CollectionViewSource.GetDefaultView(Machines);
        MachinesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(MachineListItem.OrganizationalUnitPath)));
        SelectedMachineFilter = MachineFilters[0];
        SelectedSortOption = SortOptions[0];
    }

    public string Title => "Machines";

    public string Description => "Consultez toutes les machines lues depuis WAPT. La liste est groupee par OU et affiche le nombre de packages cd48 vus sur chaque poste.";

    public IReadOnlyList<string> MachineFilters { get; }

    public IReadOnlyList<string> SortOptions { get; }

    public ObservableCollection<MachineListItem> Machines { get; }

    public ICollectionView MachinesView { get; }

    public string ResultCountText => Machines.Count switch
    {
        0 => "Aucune machine",
        1 => "1 machine",
        _ => $"{Machines.Count} machines",
    };

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var machines = await _inventoryDataService.GetMachineOverviewsAsync(cancellationToken);

        _allMachines = machines
            .Select(machine => new MachineListItem
            {
                MachineId = machine.MachineId,
                Name = machine.Name,
                FullyQualifiedDomainName = machine.FullyQualifiedDomainName ?? string.Empty,
                Site = machine.Site ?? "-",
                OrganizationalUnitPath = machine.OrganizationalUnitDisplayPath,
                Status = machine.Status ?? "-",
                LastContactAtUtc = machine.LastContactAtUtc,
                PackageCount = machine.PackageCount,
            })
            .ToList();

        ApplyFilters();
    }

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
    private async Task OpenDetailsAsync(MachineListItem? machine)
    {
        if (machine is null)
        {
            return;
        }

        var machineDetailsViewModel = new MachineDetailsViewModel(machine.MachineId, _inventoryDataService, _navigationService);
        await machineDetailsViewModel.InitializeAsync();
        _navigationService.Show(machineDetailsViewModel);
    }

    private void ApplyFilters()
    {
        var recentThreshold = DateTimeOffset.UtcNow.AddDays(-2);
        IEnumerable<MachineListItem> filteredMachines = _allMachines
            .Where(MatchesSearch)
            .Where(machine => SelectedMachineFilter switch
            {
                "Contact recent" => machine.LastContactAtUtc is not null && machine.LastContactAtUtc >= recentThreshold,
                "Avec packages cd48" => machine.PackageCount > 0,
                _ => true,
            });

        filteredMachines = SelectedSortOption switch
        {
            "OU puis nom" => filteredMachines.OrderBy(machine => machine.OrganizationalUnitPath).ThenBy(machine => machine.Name),
            "Nom (Z-A)" => filteredMachines.OrderByDescending(machine => machine.Name),
            "Dernier contact" => filteredMachines.OrderByDescending(machine => machine.LastContactAtUtc ?? DateTimeOffset.MinValue).ThenBy(machine => machine.Name),
            "Nombre de paquets cd48" => filteredMachines.OrderByDescending(machine => machine.PackageCount).ThenBy(machine => machine.Name),
            _ => filteredMachines.OrderBy(machine => machine.Name),
        };

        Machines.Clear();

        foreach (var machine in filteredMachines)
        {
            Machines.Add(machine);
        }

        OnPropertyChanged(nameof(ResultCountText));
        MachinesView.Refresh();
    }

    private bool MatchesSearch(MachineListItem machine)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return machine.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || machine.FullyQualifiedDomainName.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || machine.Site.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || machine.OrganizationalUnitPath.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || machine.Status.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }
}