namespace WaptInventory.Desktop.ViewModels;

public sealed class NavigationItemViewModel
{
    public NavigationItemViewModel(string viewKey, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(viewKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

        ViewKey = viewKey;
        DisplayName = displayName;
    }

    public string ViewKey { get; }

    public string DisplayName { get; }
}