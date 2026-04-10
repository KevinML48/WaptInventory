using CommunityToolkit.Mvvm.ComponentModel;
using WaptInventory.Desktop.ViewModels;

namespace WaptInventory.Desktop.Services;

public sealed partial class NavigationService : ObservableObject
{
    private readonly IReadOnlyDictionary<string, Func<ViewModelBase>> _viewModelFactories;

    public NavigationService(IReadOnlyDictionary<string, Func<ViewModelBase>> viewModelFactories)
    {
        _viewModelFactories = viewModelFactories ?? throw new ArgumentNullException(nameof(viewModelFactories));
    }

    [ObservableProperty]
    private ViewModelBase? currentViewModel;

    public ViewModelBase Navigate(string viewKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(viewKey);

        if (!_viewModelFactories.TryGetValue(viewKey, out var viewModelFactory))
        {
            throw new InvalidOperationException($"No view model is registered for key '{viewKey}'.");
        }

        CurrentViewModel = viewModelFactory();

        return CurrentViewModel;
    }

    public void Show(ViewModelBase viewModel)
    {
        CurrentViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }
}