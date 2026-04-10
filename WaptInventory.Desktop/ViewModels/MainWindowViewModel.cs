using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    public const string DashboardViewKey = "Dashboard";
    public const string MachinesViewKey = "Machines";
    public const string PackagesViewKey = "Packages";
    public const string ActivityViewKey = "Activity";
    public const string SettingsViewKey = "Settings";

    private readonly NavigationService _navigationService;

    public MainWindowViewModel(NavigationService navigationService)
    {
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        _navigationService.PropertyChanged += OnNavigationServicePropertyChanged;

        NavigationItems = new ObservableCollection<NavigationItemViewModel>
        {
            new(DashboardViewKey, "Dashboard", "Vue d'ensemble, actions de synchronisation et indicateurs du parc.", "PILOTAGE"),
            new(MachinesViewKey, "Machines", "Analyse du parc par OU, activite des postes et details logiciels.", "PARC"),
            new(PackagesViewKey, "Paquets", "Catalogue cd48, couverture machine et consultation detaillee.", "CATALOGUE"),
            new(ActivityViewKey, "Activite", "Historique des lectures WAPT, modes lances et diagnostics exploitables.", "SYNCHRO"),
            new(SettingsViewKey, "Parametres", "Connexion WAPT, profil local et options techniques avancees.", "CONFIGURATION"),
        };

        SelectedNavigationItem = NavigationItems[0];
    }

    public string ApplicationTitle => "WaptInventory";

    public string SelectedViewTitle => SelectedNavigationItem?.DisplayName ?? ApplicationTitle;

    public string SelectedViewDescription => SelectedNavigationItem?.Description ?? "Console d'administration WAPT.";

    public string SelectedViewSectionLabel => SelectedNavigationItem?.SectionLabel ?? "CONSOLE";

    public ViewModelBase? CurrentViewModel => _navigationService.CurrentViewModel;

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }

    [ObservableProperty]
    private NavigationItemViewModel? selectedNavigationItem;

    partial void OnSelectedNavigationItemChanged(NavigationItemViewModel? value)
    {
        OnPropertyChanged(nameof(SelectedViewTitle));
        OnPropertyChanged(nameof(SelectedViewDescription));
        OnPropertyChanged(nameof(SelectedViewSectionLabel));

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