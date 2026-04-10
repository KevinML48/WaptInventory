using System.IO;

namespace WaptInventory.Core.Settings;

public sealed class LocalStorageSettings
{
    public string ApplicationDirectoryName { get; init; } = "WaptInventory";

    public string DataDirectoryName { get; init; } = "Data";

    public string LogsDirectoryName { get; init; } = "Logs";

    public string DatabaseFileName { get; init; } = "waptinventory.db";

    public string GetApplicationDirectoryPath()
    {
        var localApplicationDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localApplicationDataPath, ApplicationDirectoryName);
    }

    public string GetDataDirectoryPath()
    {
        return Path.Combine(GetApplicationDirectoryPath(), DataDirectoryName);
    }

    public string GetLogsDirectoryPath()
    {
        return Path.Combine(GetApplicationDirectoryPath(), LogsDirectoryName);
    }

    public string GetDatabaseFilePath()
    {
        return Path.Combine(GetDataDirectoryPath(), DatabaseFileName);
    }

    public string GetLogFilePath(string logFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logFileName);

        return Path.Combine(GetLogsDirectoryPath(), logFileName);
    }
}