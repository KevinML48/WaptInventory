using System.IO;

namespace WaptInventory.Core.Settings;

public sealed class DatabaseSettings
{
    public string ApplicationDirectoryName { get; init; } = "WaptInventory";

    public string DataDirectoryName { get; init; } = "Data";

    public string DatabaseFileName { get; init; } = "waptinventory.db";

    public string GetDatabaseFilePath()
    {
        var localStorageSettings = new LocalStorageSettings
        {
            ApplicationDirectoryName = ApplicationDirectoryName,
            DataDirectoryName = DataDirectoryName,
            DatabaseFileName = DatabaseFileName,
        };

        return localStorageSettings.GetDatabaseFilePath();
    }
}