using WaptInventory.Core.Settings;

namespace WaptInventory.WaptBridge.Settings;

public sealed class BridgeRunnerSettings
{
    public TimeSpan DefaultTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public string ApplicationDirectoryName { get; init; } = "WaptInventory";

    public string LogsDirectoryName { get; init; } = "Logs";

    public string LogFileName { get; init; } = "waptbridge.log";

    public string? LogFilePath { get; init; }

    public string GetResolvedLogFilePath()
    {
        if (!string.IsNullOrWhiteSpace(LogFilePath))
        {
            return LogFilePath;
        }

        var localStorageSettings = new LocalStorageSettings
        {
            ApplicationDirectoryName = ApplicationDirectoryName,
            LogsDirectoryName = LogsDirectoryName,
        };

        return localStorageSettings.GetLogFilePath(LogFileName);
    }
}