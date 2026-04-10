using System.Collections.ObjectModel;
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
            "Avec packages",
        };

        SortOptions = new[]
        {
            "Nom (A-Z)",
            "Nom (Z-A)",
            "Dernier contact",
            "Nombre de paquets",
        };

        Machines = new ObservableCollection<MachineListItem>();
        SelectedMachineFilter = MachineFilters[0];
        SelectedSortOption = SortOptions[0];
    }

    public string Title => "Machines";

    public string Description => "Consultez les machines lues depuis le serveur WAPT connecte. La liste affiche le cache local issu de la derniere lecture WAPT.";

    public IReadOnlyList<string> MachineFilters { get; }

    public IReadOnlyList<string> SortOptions { get; }

    public ObservableCollection<MachineListItem> Machines { get; }

    public string ResultCountText => Machines.Count switch
    {
        0 => "Aucune machine",
        1 => "1 machine",
        _ => $"{Machines.Count} machines",
    };

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var machines = await _inventoryDataService.GetMachinesAsync(cancellationToken);

        _allMachines = machines
            .Select(machine => new MachineListItem
            {
                MachineId = machine.Id,
                Name = machine.Hostname,
                LastContactAtUtc = machine.LastSeenAtUtc,
                PackageCount = machine.MachinePackages.Count,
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
            .Where(machine => MatchesSearch(machine))
            .Where(machine => SelectedMachineFilter switch
            {
                "Contact recent" => machine.LastContactAtUtc is not null && machine.LastContactAtUtc >= recentThreshold,
                "Avec packages" => machine.PackageCount > 0,
                _ => true,
            });

        filteredMachines = SelectedSortOption switch
        {
            "Nom (Z-A)" => filteredMachines.OrderByDescending(machine => machine.Name),
            "Dernier contact" => filteredMachines.OrderByDescending(machine => machine.LastContactAtUtc ?? DateTimeOffset.MinValue).ThenBy(machine => machine.Name),
            "Nombre de paquets" => filteredMachines.OrderByDescending(machine => machine.PackageCount).ThenBy(machine => machine.Name),
            _ => filteredMachines.OrderBy(machine => machine.Name),
        };

        Machines.Clear();

        foreach (var machine in filteredMachines)
        {
            Machines.Add(machine);
        }

        OnPropertyChanged(nameof(ResultCountText));
    }

    private bool MatchesSearch(MachineListItem machine)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return machine.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }
}