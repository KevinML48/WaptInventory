namespace WaptInventory.Desktop.ViewModels;

public sealed class NavigationItemViewModel
{
    public NavigationItemViewModel(string viewKey, string displayName, string description, string sectionLabel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(viewKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(sectionLabel);

        ViewKey = viewKey;
        DisplayName = displayName;
        Description = description;
        SectionLabel = sectionLabel;
    }

    public string ViewKey { get; }

    public string DisplayName { get; }

    public string Description { get; }

    public string SectionLabel { get; }
}