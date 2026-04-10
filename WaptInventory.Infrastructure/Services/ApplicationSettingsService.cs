using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Models;
using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Infrastructure.Data;

namespace WaptInventory.Infrastructure.Services;

public sealed class ApplicationSettingsService : IApplicationSettingsService
{
    private static readonly string[] ManagedKeys =
    {
        WaptApplicationSettingKeys.AuthenticationMode,
        WaptApplicationSettingKeys.LegacyBridgePythonPath,
        WaptApplicationSettingKeys.BridgeExecutablePath,
        WaptApplicationSettingKeys.BridgeScriptPath,
        WaptApplicationSettingKeys.PythonExecutablePath,
        WaptApplicationSettingKeys.ClientPkcs12Path,
        WaptApplicationSettingKeys.ClientPkcs12Password,
        WaptApplicationSettingKeys.ClientCertificatePath,
        WaptApplicationSettingKeys.ClientPrivateKeyPath,
        WaptApplicationSettingKeys.ServerCertificateAuthorityPath,
        WaptApplicationSettingKeys.VerifySsl,
        WaptApplicationSettingKeys.WaptServerUrl,
        WaptApplicationSettingKeys.ConnectionProfileName,
        WaptApplicationSettingKeys.UserName,
        WaptApplicationSettingKeys.ConnectionPassword,
        WaptApplicationSettingKeys.BridgeArguments,
        WaptApplicationSettingKeys.WorkingDirectory,
        WaptApplicationSettingKeys.TimeoutSeconds,
    };

    private readonly SqliteAppDbContextFactory _dbContextFactory;
    private readonly WaptApplicationSettings _startupFallbackSettings;
    private readonly LocalStorageSettings _localStorageSettings;

    public ApplicationSettingsService(
        SqliteAppDbContextFactory dbContextFactory,
        WaptApplicationSettings? startupFallbackSettings = null,
        LocalStorageSettings? localStorageSettings = null)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _startupFallbackSettings = startupFallbackSettings ?? new WaptApplicationSettings
        {
            PythonExecutablePath = "python.exe",
            VerifySsl = true,
            TimeoutSeconds = 90,
        };
        _localStorageSettings = localStorageSettings ?? new LocalStorageSettings();
    }

    public LocalStorageSettings GetLocalStorageSettings()
    {
        return _localStorageSettings;
    }

    public async Task<WaptApplicationSettings> GetWaptApplicationSettingsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        var settingEntries = await dbContext.AppSettings
            .AsNoTracking()
            .Where(setting => ManagedKeys.Contains(setting.Key))
            .ToListAsync(cancellationToken);

        var settings = settingEntries.ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.OrdinalIgnoreCase);

        return MergeWithFallback(settings);
    }

    public async Task SaveWaptApplicationSettingsAsync(WaptApplicationSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.TimeoutSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "TimeoutSeconds must be greater than zero.");
        }

        await using var dbContext = _dbContextFactory.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var existingSettingEntries = await dbContext.AppSettings
            .Where(setting => ManagedKeys.Contains(setting.Key))
            .ToListAsync(cancellationToken);

        var existingSettings = existingSettingEntries.ToDictionary(setting => setting.Key, StringComparer.OrdinalIgnoreCase);

        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.AuthenticationMode, NormalizeAuthenticationModeValue(settings.AuthenticationMode));
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.BridgeExecutablePath, settings.BridgeExecutablePath);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.BridgeScriptPath, settings.BridgeScriptPath);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.PythonExecutablePath, settings.PythonExecutablePath);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.ClientPkcs12Path, settings.ClientPkcs12Path);
        UpsertSecretSetting(dbContext, existingSettings, WaptApplicationSettingKeys.ClientPkcs12Password, settings.ClientPkcs12Password);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.ClientCertificatePath, settings.ClientCertificatePath);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.ClientPrivateKeyPath, settings.ClientPrivateKeyPath);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.ServerCertificateAuthorityPath, settings.ServerCertificateAuthorityPath);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.VerifySsl, settings.VerifySsl ? "true" : "false");
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.WaptServerUrl, settings.WaptServerUrl);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.ConnectionProfileName, settings.ConnectionProfileName);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.UserName, settings.UserName);
        UpsertSecretSetting(dbContext, existingSettings, WaptApplicationSettingKeys.ConnectionPassword, settings.ConnectionPassword);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.BridgeArguments, settings.BridgeArguments);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.WorkingDirectory, settings.WorkingDirectory);
        UpsertSetting(dbContext, existingSettings, WaptApplicationSettingKeys.TimeoutSeconds, settings.TimeoutSeconds.ToString());
        RemoveSetting(dbContext, existingSettings, WaptApplicationSettingKeys.LegacyBridgePythonPath);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private WaptApplicationSettings MergeWithFallback(IReadOnlyDictionary<string, string?> settings)
    {
        var authenticationMode = ParseAuthenticationMode(settings);
        var configuredBridgeExecutablePath = GetSettingValue(settings, WaptApplicationSettingKeys.BridgeExecutablePath);
        var configuredBridgeScriptPath = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.BridgeScriptPath),
            GetSettingValue(settings, WaptApplicationSettingKeys.LegacyBridgePythonPath));
        var configuredWorkingDirectory = GetSettingValue(settings, WaptApplicationSettingKeys.WorkingDirectory);
        var bridgeExecutablePath = Coalesce(
            configuredBridgeExecutablePath,
            _startupFallbackSettings.BridgeExecutablePath);
        var bridgeScriptPath = !string.IsNullOrWhiteSpace(configuredBridgeScriptPath)
            ? configuredBridgeScriptPath
            : string.IsNullOrWhiteSpace(configuredBridgeExecutablePath)
                ? _startupFallbackSettings.BridgeScriptPath
                : null;
        var pythonExecutablePath = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.PythonExecutablePath),
            _startupFallbackSettings.PythonExecutablePath,
            "python.exe");
        var clientPkcs12Path = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.ClientPkcs12Path),
            _startupFallbackSettings.ClientPkcs12Path);
        var clientPkcs12Password = CoalesceSecret(
            GetSecretSettingValue(settings, WaptApplicationSettingKeys.ClientPkcs12Password),
            _startupFallbackSettings.ClientPkcs12Password);
        var clientCertificatePath = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.ClientCertificatePath),
            _startupFallbackSettings.ClientCertificatePath);
        var clientPrivateKeyPath = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.ClientPrivateKeyPath),
            _startupFallbackSettings.ClientPrivateKeyPath);
        var serverCertificateAuthorityPath = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.ServerCertificateAuthorityPath),
            _startupFallbackSettings.ServerCertificateAuthorityPath);
        var verifySsl = ParseBoolean(settings, WaptApplicationSettingKeys.VerifySsl, _startupFallbackSettings.VerifySsl);
        var waptServerUrl = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.WaptServerUrl),
            _startupFallbackSettings.WaptServerUrl);
        var connectionProfileName = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.ConnectionProfileName),
            _startupFallbackSettings.ConnectionProfileName);
        var userName = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.UserName),
            _startupFallbackSettings.UserName);
        var connectionPassword = CoalesceSecret(
            GetSecretSettingValue(settings, WaptApplicationSettingKeys.ConnectionPassword),
            _startupFallbackSettings.ConnectionPassword);
        var bridgeArguments = Coalesce(
            GetSettingValue(settings, WaptApplicationSettingKeys.BridgeArguments),
            _startupFallbackSettings.BridgeArguments);
        var workingDirectory = !string.IsNullOrWhiteSpace(configuredWorkingDirectory)
            ? configuredWorkingDirectory
            : string.IsNullOrWhiteSpace(configuredBridgeExecutablePath)
                ? _startupFallbackSettings.WorkingDirectory
                : null;
        var timeoutSeconds = ParseTimeout(settings, _startupFallbackSettings.TimeoutSeconds);

        if (!WaptAuthenticationModeResolver.IsExplicit(authenticationMode))
        {
            authenticationMode = WaptAuthenticationModeResolver.Infer(new WaptApplicationSettings
            {
                ClientPkcs12Path = clientPkcs12Path,
                ClientPkcs12Password = clientPkcs12Password,
                ClientCertificatePath = clientCertificatePath,
                ClientPrivateKeyPath = clientPrivateKeyPath,
                UserName = userName,
                ConnectionPassword = connectionPassword,
            });
        }

        return new WaptApplicationSettings
        {
            AuthenticationMode = authenticationMode,
            BridgeExecutablePath = bridgeExecutablePath,
            BridgeScriptPath = bridgeScriptPath,
            PythonExecutablePath = pythonExecutablePath,
            ClientPkcs12Path = clientPkcs12Path,
            ClientPkcs12Password = clientPkcs12Password,
            ClientCertificatePath = clientCertificatePath,
            ClientPrivateKeyPath = clientPrivateKeyPath,
            ServerCertificateAuthorityPath = serverCertificateAuthorityPath,
            VerifySsl = verifySsl,
            WaptServerUrl = waptServerUrl,
            ConnectionProfileName = connectionProfileName,
            UserName = userName,
            ConnectionPassword = connectionPassword,
            BridgeArguments = bridgeArguments,
            WorkingDirectory = workingDirectory,
            TimeoutSeconds = timeoutSeconds,
        };
    }

    private static WaptAuthenticationMode ParseAuthenticationMode(IReadOnlyDictionary<string, string?> settings)
    {
        return WaptAuthenticationModeResolver.TryParse(
            GetSettingValue(settings, WaptApplicationSettingKeys.AuthenticationMode),
            out var authenticationMode)
            ? authenticationMode
            : WaptAuthenticationMode.Unspecified;
    }

    private static string? GetSettingValue(IReadOnlyDictionary<string, string?> settings, string key)
    {
        return settings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
    }

    private static string? GetSecretSettingValue(IReadOnlyDictionary<string, string?> settings, string key)
    {
        return settings.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value)
            ? value
            : null;
    }

    private static int ParseTimeout(IReadOnlyDictionary<string, string?> settings, int fallbackTimeoutSeconds)
    {
        var timeoutValue = GetSettingValue(settings, WaptApplicationSettingKeys.TimeoutSeconds);

        return int.TryParse(timeoutValue, out var timeoutSeconds) && timeoutSeconds > 0
            ? timeoutSeconds
            : fallbackTimeoutSeconds > 0 ? fallbackTimeoutSeconds : 90;
    }

    private static bool ParseBoolean(
        IReadOnlyDictionary<string, string?> settings,
        string key,
        bool fallbackValue)
    {
        var value = GetSettingValue(settings, key);

        return value?.Trim().ToUpperInvariant() switch
        {
            "1" or "TRUE" or "YES" or "ON" => true,
            "0" or "FALSE" or "NO" or "OFF" => false,
            _ => fallbackValue,
        };
    }

    private static void UpsertSetting(
        AppDbContext dbContext,
        IDictionary<string, AppSetting> existingSettings,
        string key,
        string? value)
    {
        if (existingSettings.TryGetValue(key, out var existingSetting))
        {
            existingSetting.Value = NormalizeValue(value);
            existingSetting.UpdatedAtUtc = DateTimeOffset.UtcNow;
            return;
        }

        var newSetting = new AppSetting
        {
            Key = key,
            Value = NormalizeValue(value),
            UpdatedAtUtc = DateTimeOffset.UtcNow,
        };

        dbContext.AppSettings.Add(newSetting);
        existingSettings[key] = newSetting;
    }

    private static void UpsertSecretSetting(
        AppDbContext dbContext,
        IDictionary<string, AppSetting> existingSettings,
        string key,
        string? value)
    {
        if (existingSettings.TryGetValue(key, out var existingSetting))
        {
            existingSetting.Value = NormalizeSecretValue(value);
            existingSetting.UpdatedAtUtc = DateTimeOffset.UtcNow;
            return;
        }

        var newSetting = new AppSetting
        {
            Key = key,
            Value = NormalizeSecretValue(value),
            UpdatedAtUtc = DateTimeOffset.UtcNow,
        };

        dbContext.AppSettings.Add(newSetting);
        existingSettings[key] = newSetting;
    }

    private static void RemoveSetting(
        AppDbContext dbContext,
        IDictionary<string, AppSetting> existingSettings,
        string key)
    {
        if (!existingSettings.TryGetValue(key, out var existingSetting))
        {
            return;
        }

        dbContext.AppSettings.Remove(existingSetting);
        existingSettings.Remove(key);
    }

    private static string? Coalesce(params string?[] values)
    {
        foreach (var value in values)
        {
            var normalizedValue = NormalizeValue(value);

            if (!string.IsNullOrWhiteSpace(normalizedValue))
            {
                return normalizedValue;
            }
        }

        return null;
    }

    private static string? CoalesceSecret(params string?[] values)
    {
        foreach (var value in values)
        {
            var normalizedValue = NormalizeSecretValue(value);

            if (normalizedValue is not null)
            {
                return normalizedValue;
            }
        }

        return null;
    }

    private static string? NormalizeValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string? NormalizeSecretValue(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static string? NormalizeAuthenticationModeValue(WaptAuthenticationMode authenticationMode)
    {
        return WaptAuthenticationModeResolver.IsExplicit(authenticationMode)
            ? authenticationMode.ToString()
            : null;
    }
}