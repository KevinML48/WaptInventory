using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    public const string DashboardViewKey = "Dashboard";
    public const string PackagesViewKey = "Packages";
    public const string MachinesViewKey = "Machines";
    public const string SettingsViewKey = "Settings";

    private readonly NavigationService _navigationService;

    public MainWindowViewModel(NavigationService navigationService)
    {
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        _navigationService.PropertyChanged += OnNavigationServicePropertyChanged;

        NavigationItems = new ObservableCollection<NavigationItemViewModel>
        {
            new(DashboardViewKey, "Dashboard"),
            new(PackagesViewKey, "Packages"),
            new(MachinesViewKey, "Machines"),
            new(SettingsViewKey, "Settings"),
        };

        SelectedNavigationItem = NavigationItems[0];
    }

    public string ApplicationTitle => "WaptInventory";

    public ViewModelBase? CurrentViewModel => _navigationService.CurrentViewModel;

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }

    [ObservableProperty]
    private NavigationItemViewModel? selectedNavigationItem;

    partial void OnSelectedNavigationItemChanged(NavigationItemViewModel? value)
    {
        if (value is null)
        {
            return;
        }

        _navigationService.Navigate(value.ViewKey);
    }

    private void OnNavigationServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NavigationService.CurrentViewModel))
        {
            OnPropertyChanged(nameof(CurrentViewModel));
        }
    }
}