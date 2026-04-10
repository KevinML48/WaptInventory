using System.IO;

namespace WaptInventory.Core.Settings;

public static class WaptInstalledConfigurationResolver
{
    private const string ConfigPathEnvironmentVariableName = "WAPTINVENTORY_WAPT_CONFIG_PATH";
    private const string RuntimeDirectoryEnvironmentVariableName = "WAPTINVENTORY_WAPT_RUNTIME_DIR";

    public static string? ResolveLocalWaptConfigPath(IEnumerable<string>? candidateConfigPaths = null)
    {
        foreach (var candidateConfigPath in candidateConfigPaths ?? GetDefaultConfigPaths())
        {
            var normalizedCandidatePath = NormalizeValue(candidateConfigPath);
            if (!string.IsNullOrWhiteSpace(normalizedCandidatePath) && File.Exists(normalizedCandidatePath))
            {
                return normalizedCandidatePath;
            }
        }

        return null;
    }

    public static string? ResolveLocalWaptRuntimeDirectory(IEnumerable<string>? candidateInstallationDirectories = null)
    {
        var runtimeDirectoryFromEnvironment = NormalizeValue(Environment.GetEnvironmentVariable(RuntimeDirectoryEnvironmentVariableName));
        if (!string.IsNullOrWhiteSpace(runtimeDirectoryFromEnvironment)
            && Directory.Exists(runtimeDirectoryFromEnvironment)
            && File.Exists(Path.Combine(runtimeDirectoryFromEnvironment, "python.exe"))
            && File.Exists(Path.Combine(runtimeDirectoryFromEnvironment, "common.py")))
        {
            return runtimeDirectoryFromEnvironment;
        }

        foreach (var installationDirectory in candidateInstallationDirectories ?? GetDefaultInstallationDirectories())
        {
            var normalizedInstallationDirectory = NormalizeValue(installationDirectory);
            if (string.IsNullOrWhiteSpace(normalizedInstallationDirectory) || !Directory.Exists(normalizedInstallationDirectory))
            {
                continue;
            }

            if (File.Exists(Path.Combine(normalizedInstallationDirectory, "python.exe"))
                && File.Exists(Path.Combine(normalizedInstallationDirectory, "common.py")))
            {
                return normalizedInstallationDirectory;
            }
        }

        return null;
    }

    public static string? ResolveLocalWaptPythonExecutablePath(
        string? configuredPythonExecutablePath = null,
        IEnumerable<string>? candidateInstallationDirectories = null)
    {
        var normalizedConfiguredPythonExecutablePath = NormalizeValue(configuredPythonExecutablePath);
        if (!string.IsNullOrWhiteSpace(normalizedConfiguredPythonExecutablePath)
            && !IsGenericPythonCommand(normalizedConfiguredPythonExecutablePath))
        {
            return normalizedConfiguredPythonExecutablePath;
        }

        var runtimeDirectory = ResolveLocalWaptRuntimeDirectory(candidateInstallationDirectories);
        if (!string.IsNullOrWhiteSpace(runtimeDirectory))
        {
            return Path.Combine(runtimeDirectory, "python.exe");
        }

        return normalizedConfiguredPythonExecutablePath;
    }

    public static string? ResolveServerUrl(string? configuredServerUrl, IEnumerable<string>? candidateConfigPaths = null)
    {
        var normalizedConfiguredServerUrl = NormalizeValue(configuredServerUrl);
        if (!string.IsNullOrWhiteSpace(normalizedConfiguredServerUrl))
        {
            return normalizedConfiguredServerUrl;
        }

        return ResolveEffectiveSettings(
                new WaptApplicationSettings
                {
                    WaptServerUrl = configuredServerUrl,
                },
                candidateConfigPaths)
            .WaptServerUrl;
    }

    public static WaptApplicationSettings ResolveEffectiveSettings(
        WaptApplicationSettings configuredSettings,
        IEnumerable<string>? candidateConfigPaths = null)
    {
        ArgumentNullException.ThrowIfNull(configuredSettings);

        var installedConfiguration = ResolveInstalledConfiguration(candidateConfigPaths ?? GetDefaultConfigPaths());
        var authenticationMode = WaptAuthenticationModeResolver.Resolve(configuredSettings);

        return authenticationMode switch
        {
            WaptAuthenticationMode.UserNamePassword => ResolveUserNamePasswordSettings(configuredSettings),
            WaptAuthenticationMode.ClientCertificate => ResolveClientCertificateSettings(configuredSettings),
            _ => ResolveAutomaticSettings(configuredSettings, installedConfiguration),
        };
    }

    public static WaptApplicationSettings PrepareForPersistence(WaptApplicationSettings configuredSettings)
    {
        ArgumentNullException.ThrowIfNull(configuredSettings);

        var authenticationMode = WaptAuthenticationModeResolver.Resolve(configuredSettings);
        var explicitClientPkcs12Path = NormalizeValue(configuredSettings.ClientPkcs12Path);
        var explicitClientCertificatePath = NormalizeValue(configuredSettings.ClientCertificatePath);
        var explicitClientPrivateKeyPath = NormalizeValue(configuredSettings.ClientPrivateKeyPath);
        var resolvedExplicitPrivateKeyPath = Coalesce(
            explicitClientPrivateKeyPath,
            TryResolveCompanionPrivateKeyPath(explicitClientCertificatePath));

        return authenticationMode switch
        {
            WaptAuthenticationMode.UserNamePassword => CreateResolvedSettings(
                configuredSettings,
                authenticationMode,
                clientPkcs12Path: null,
                clientPkcs12Password: null,
                clientCertificatePath: null,
                clientPrivateKeyPath: null,
                serverCertificateAuthorityPath: NormalizeValue(configuredSettings.ServerCertificateAuthorityPath),
                waptServerUrl: NormalizeValue(configuredSettings.WaptServerUrl),
                userName: NormalizeValue(configuredSettings.UserName),
                connectionPassword: NormalizeSecretValue(configuredSettings.ConnectionPassword)),

            WaptAuthenticationMode.ClientCertificate => CreateResolvedSettings(
                configuredSettings,
                authenticationMode,
                clientPkcs12Path: explicitClientPkcs12Path,
                clientPkcs12Password: string.IsNullOrWhiteSpace(explicitClientPkcs12Path)
                    ? null
                    : NormalizeSecretValue(configuredSettings.ClientPkcs12Password),
                clientCertificatePath: string.IsNullOrWhiteSpace(explicitClientPkcs12Path)
                    ? explicitClientCertificatePath
                    : null,
                clientPrivateKeyPath: string.IsNullOrWhiteSpace(explicitClientPkcs12Path)
                    ? resolvedExplicitPrivateKeyPath
                    : null,
                serverCertificateAuthorityPath: NormalizeValue(configuredSettings.ServerCertificateAuthorityPath),
                waptServerUrl: NormalizeValue(configuredSettings.WaptServerUrl),
                userName: null,
                connectionPassword: null),

            _ => CreateResolvedSettings(
                configuredSettings,
                WaptAuthenticationMode.AutomaticFromLocalWapt,
                clientPkcs12Path: null,
                clientPkcs12Password: null,
                clientCertificatePath: null,
                clientPrivateKeyPath: null,
                serverCertificateAuthorityPath: null,
                waptServerUrl: null,
                userName: NormalizeValue(configuredSettings.UserName),
                connectionPassword: NormalizeSecretValue(configuredSettings.ConnectionPassword)),
        };
    }

    private static WaptApplicationSettings ResolveAutomaticSettings(
        WaptApplicationSettings configuredSettings,
        InstalledConfiguration installedConfiguration)
    {
        var resolvedClientPkcs12Path = installedConfiguration.ClientPkcs12Path;
        var resolvedClientCertificatePath = string.IsNullOrWhiteSpace(resolvedClientPkcs12Path)
            ? installedConfiguration.ClientCertificatePath
            : null;
        var resolvedClientPrivateKeyPath = string.IsNullOrWhiteSpace(resolvedClientPkcs12Path)
            ? installedConfiguration.ClientPrivateKeyPath
            : null;

        return CreateResolvedSettings(
            configuredSettings,
            WaptAuthenticationMode.AutomaticFromLocalWapt,
            resolvedClientPkcs12Path,
            null,
            resolvedClientCertificatePath,
            resolvedClientPrivateKeyPath,
            installedConfiguration.ServerCertificateAuthorityPath,
            installedConfiguration.ServerUrl,
            userName: NormalizeValue(configuredSettings.UserName),
            connectionPassword: NormalizeSecretValue(configuredSettings.ConnectionPassword));
    }

    private static WaptApplicationSettings ResolveUserNamePasswordSettings(WaptApplicationSettings configuredSettings)
    {
        return CreateResolvedSettings(
            configuredSettings,
            WaptAuthenticationMode.UserNamePassword,
            clientPkcs12Path: null,
            clientPkcs12Password: null,
            clientCertificatePath: null,
            clientPrivateKeyPath: null,
            serverCertificateAuthorityPath: NormalizeValue(configuredSettings.ServerCertificateAuthorityPath),
            waptServerUrl: NormalizeValue(configuredSettings.WaptServerUrl),
            userName: NormalizeValue(configuredSettings.UserName),
            connectionPassword: NormalizeSecretValue(configuredSettings.ConnectionPassword));
    }

    private static WaptApplicationSettings ResolveClientCertificateSettings(WaptApplicationSettings configuredSettings)
    {
        var explicitClientPkcs12Path = NormalizeValue(configuredSettings.ClientPkcs12Path);
        var explicitClientCertificatePath = NormalizeValue(configuredSettings.ClientCertificatePath);
        var explicitClientPrivateKeyPath = NormalizeValue(configuredSettings.ClientPrivateKeyPath);
        var resolvedExplicitPrivateKeyPath = Coalesce(
            explicitClientPrivateKeyPath,
            TryResolveCompanionPrivateKeyPath(explicitClientCertificatePath));

        return CreateResolvedSettings(
            configuredSettings,
            WaptAuthenticationMode.ClientCertificate,
            clientPkcs12Path: explicitClientPkcs12Path,
            clientPkcs12Password: string.IsNullOrWhiteSpace(explicitClientPkcs12Path)
                ? null
                : NormalizeSecretValue(configuredSettings.ClientPkcs12Password),
            clientCertificatePath: string.IsNullOrWhiteSpace(explicitClientPkcs12Path)
                ? explicitClientCertificatePath
                : null,
            clientPrivateKeyPath: string.IsNullOrWhiteSpace(explicitClientPkcs12Path)
                ? resolvedExplicitPrivateKeyPath
                : null,
            serverCertificateAuthorityPath: NormalizeValue(configuredSettings.ServerCertificateAuthorityPath),
            waptServerUrl: NormalizeValue(configuredSettings.WaptServerUrl),
            userName: null,
            connectionPassword: null);
    }

    private static WaptApplicationSettings CreateResolvedSettings(
        WaptApplicationSettings configuredSettings,
        WaptAuthenticationMode authenticationMode,
        string? clientPkcs12Path,
        string? clientPkcs12Password,
        string? clientCertificatePath,
        string? clientPrivateKeyPath,
        string? serverCertificateAuthorityPath,
        string? waptServerUrl,
        string? userName,
        string? connectionPassword)
    {
        return new WaptApplicationSettings
        {
            AuthenticationMode = authenticationMode,
            BridgeExecutablePath = NormalizeValue(configuredSettings.BridgeExecutablePath),
            BridgeScriptPath = NormalizeValue(configuredSettings.BridgeScriptPath),
            PythonExecutablePath = ResolvePythonExecutablePath(configuredSettings, authenticationMode),
            ClientPkcs12Path = clientPkcs12Path,
            ClientPkcs12Password = clientPkcs12Password,
            ClientCertificatePath = clientCertificatePath,
            ClientPrivateKeyPath = clientPrivateKeyPath,
            ServerCertificateAuthorityPath = serverCertificateAuthorityPath,
            VerifySsl = configuredSettings.VerifySsl,
            WaptServerUrl = waptServerUrl,
            ConnectionProfileName = NormalizeValue(configuredSettings.ConnectionProfileName),
            UserName = userName,
            ConnectionPassword = connectionPassword,
            BridgeArguments = NormalizeValue(configuredSettings.BridgeArguments),
            WorkingDirectory = NormalizeValue(configuredSettings.WorkingDirectory),
            TimeoutSeconds = configuredSettings.TimeoutSeconds,
        };
    }

    public static string? ResolveClientPkcs12Password(
        WaptApplicationSettings configuredSettings,
        IEnumerable<string>? candidateConfigPaths = null)
    {
        ArgumentNullException.ThrowIfNull(configuredSettings);

        var authenticationMode = WaptAuthenticationModeResolver.Resolve(configuredSettings);
        if (authenticationMode == WaptAuthenticationMode.UserNamePassword)
        {
            return null;
        }
        if (authenticationMode == WaptAuthenticationMode.ClientCertificate)
        {
            var certificateModeSettings = ResolveEffectiveSettings(configuredSettings, candidateConfigPaths);
            return string.IsNullOrWhiteSpace(certificateModeSettings.ClientPkcs12Path)
                ? null
                : NormalizeSecretValue(configuredSettings.ClientPkcs12Password);
        }

        var installedConfiguration = ResolveInstalledConfiguration(candidateConfigPaths ?? GetDefaultConfigPaths());
        if (string.IsNullOrWhiteSpace(installedConfiguration.ClientPkcs12Password))
        {
            return null;
        }

        var effectiveSettings = ResolveEffectiveSettings(configuredSettings, candidateConfigPaths);
        return PathsAreEquivalent(effectiveSettings.ClientPkcs12Path, installedConfiguration.ClientPkcs12Path)
            ? installedConfiguration.ClientPkcs12Password
            : null;
    }

    public static string? ResolveClientPrivateKeyPassword(
        WaptApplicationSettings configuredSettings,
        IEnumerable<string>? candidateConfigPaths = null)
    {
        ArgumentNullException.ThrowIfNull(configuredSettings);

        if (WaptAuthenticationModeResolver.Resolve(configuredSettings) != WaptAuthenticationMode.AutomaticFromLocalWapt)
        {
            return null;
        }

        var installedConfiguration = ResolveInstalledConfiguration(candidateConfigPaths ?? GetDefaultConfigPaths());
        if (string.IsNullOrWhiteSpace(installedConfiguration.ClientPrivateKeyPassword))
        {
            return null;
        }

        var effectiveSettings = ResolveEffectiveSettings(configuredSettings, candidateConfigPaths);
        return PathsAreEquivalent(effectiveSettings.ClientPrivateKeyPath, installedConfiguration.ClientPrivateKeyPath)
            ? installedConfiguration.ClientPrivateKeyPassword
            : null;
    }

    private static InstalledConfiguration ResolveInstalledConfiguration(IEnumerable<string> candidateConfigPaths)
    {
        var installedConfiguration = new InstalledConfiguration();
        var primaryConfigurationSelected = false;

        foreach (var candidateConfigPath in candidateConfigPaths)
        {
            var normalizedConfigPath = NormalizeValue(candidateConfigPath);
            if (string.IsNullOrWhiteSpace(normalizedConfigPath) || !File.Exists(normalizedConfigPath))
            {
                continue;
            }

            var candidateConfiguration = ReadInstalledConfigurationFile(normalizedConfigPath);
            if (!primaryConfigurationSelected)
            {
                if (!candidateConfiguration.HasAnyConnectionSettings())
                {
                    continue;
                }

                installedConfiguration = candidateConfiguration;
                primaryConfigurationSelected = true;
                continue;
            }

            installedConfiguration.ServerUrl ??= candidateConfiguration.ServerUrl;
            installedConfiguration.ServerCertificateAuthorityPath ??= candidateConfiguration.ServerCertificateAuthorityPath;

            if (string.IsNullOrWhiteSpace(installedConfiguration.ClientPkcs12Path)
                && string.IsNullOrWhiteSpace(installedConfiguration.ClientCertificatePath))
            {
                installedConfiguration.ClientPkcs12Path ??= candidateConfiguration.ClientPkcs12Path;
                installedConfiguration.ClientPkcs12Password ??= candidateConfiguration.ClientPkcs12Password;
                installedConfiguration.ClientCertificatePath ??= candidateConfiguration.ClientCertificatePath;
                installedConfiguration.ClientPrivateKeyPath ??= candidateConfiguration.ClientPrivateKeyPath;
                installedConfiguration.ClientPrivateKeyPassword ??= candidateConfiguration.ClientPrivateKeyPassword;
                continue;
            }

            if (!string.IsNullOrWhiteSpace(installedConfiguration.ClientCertificatePath))
            {
                installedConfiguration.ClientPrivateKeyPath ??= candidateConfiguration.ClientPrivateKeyPath;
                installedConfiguration.ClientPrivateKeyPassword ??= candidateConfiguration.ClientPrivateKeyPassword;
            }
        }

        return installedConfiguration;
    }

    private static InstalledConfiguration ReadInstalledConfigurationFile(string configPath)
    {
        var personalCertificatePath = TryReadIniValue(configPath, "personal_certificate_path", "personal_certificate");
        var personalCertificatePassword = TryReadIniValue(
            configPath,
            "personal_certificate_password",
            "private_key_password");

        return new InstalledConfiguration
        {
            ServerUrl = TryReadIniValue(configPath, "wapt_server", "server_url"),
            ServerCertificateAuthorityPath = ResolveServerCertificateAuthorityPath(
                TryReadIniValue(configPath, "verify_cert", "ca_cert", "cafile")),
            ClientPkcs12Path = ResolveInstalledClientPkcs12Path(personalCertificatePath),
            ClientPkcs12Password = NormalizeSecretValue(personalCertificatePassword),
            ClientCertificatePath = ResolveInstalledClientCertificatePath(personalCertificatePath),
            ClientPrivateKeyPath = ResolveInstalledClientPrivateKeyPath(personalCertificatePath),
            ClientPrivateKeyPassword = NormalizeValue(personalCertificatePassword),
        };
    }

    private static IEnumerable<string> GetDefaultConfigPaths()
    {
        var configPathFromEnvironment = NormalizeValue(Environment.GetEnvironmentVariable(ConfigPathEnvironmentVariableName));
        if (!string.IsNullOrWhiteSpace(configPathFromEnvironment))
        {
            yield return configPathFromEnvironment;
        }

        var localApplicationData = NormalizeValue(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if (!string.IsNullOrWhiteSpace(localApplicationData))
        {
            yield return Path.Combine(localApplicationData, "waptconsole", "waptconsole.ini");
        }

        foreach (var installationDirectory in GetDefaultInstallationDirectories())
        {
            yield return Path.Combine(installationDirectory, "wapt-get.ini");
            yield return Path.Combine(installationDirectory, "waptconsole.ini");
        }
    }

    private static IEnumerable<string> GetDefaultInstallationDirectories()
    {
        yield return @"C:\wapt";

        var programFilesX86 = NormalizeValue(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        if (!string.IsNullOrWhiteSpace(programFilesX86))
        {
            yield return Path.Combine(programFilesX86, "wapt");
        }

        var programFiles = NormalizeValue(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            yield return Path.Combine(programFiles, "wapt");
        }
    }

    private static string? ResolveInstalledClientCertificatePath(string? personalCertificatePath)
    {
        var normalizedPersonalCertificatePath = NormalizeValue(personalCertificatePath);
        if (string.IsNullOrWhiteSpace(normalizedPersonalCertificatePath))
        {
            return null;
        }

        var extension = Path.GetExtension(normalizedPersonalCertificatePath);
        if (string.Equals(extension, ".crt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".cer", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(normalizedPersonalCertificatePath)
                ? normalizedPersonalCertificatePath
                : null;
        }

        if (string.Equals(extension, ".pem", StringComparison.OrdinalIgnoreCase))
        {
            return FindFirstExistingPath(
                Path.ChangeExtension(normalizedPersonalCertificatePath, ".crt"),
                Path.ChangeExtension(normalizedPersonalCertificatePath, ".cer"),
                normalizedPersonalCertificatePath);
        }

        if (string.Equals(extension, ".p12", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".pfx", StringComparison.OrdinalIgnoreCase))
        {
            return FindFirstExistingPath(
                Path.ChangeExtension(normalizedPersonalCertificatePath, ".crt"),
                Path.ChangeExtension(normalizedPersonalCertificatePath, ".cer"),
                Path.ChangeExtension(normalizedPersonalCertificatePath, ".pem"));
        }

        return File.Exists(normalizedPersonalCertificatePath)
            ? normalizedPersonalCertificatePath
            : null;
    }

    private static string? ResolveInstalledClientPkcs12Path(string? personalCertificatePath)
    {
        var normalizedPersonalCertificatePath = NormalizeValue(personalCertificatePath);
        if (string.IsNullOrWhiteSpace(normalizedPersonalCertificatePath))
        {
            return null;
        }

        var extension = Path.GetExtension(normalizedPersonalCertificatePath);
        if (!string.Equals(extension, ".p12", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(extension, ".pfx", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return File.Exists(normalizedPersonalCertificatePath)
            ? normalizedPersonalCertificatePath
            : null;
    }

    private static string? ResolveInstalledClientPrivateKeyPath(string? personalCertificatePath)
    {
        var normalizedPersonalCertificatePath = NormalizeValue(personalCertificatePath);
        if (string.IsNullOrWhiteSpace(normalizedPersonalCertificatePath))
        {
            return null;
        }

        var extension = Path.GetExtension(normalizedPersonalCertificatePath);
        if (string.Equals(extension, ".pem", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(normalizedPersonalCertificatePath)
                ? normalizedPersonalCertificatePath
                : null;
        }

        return FindFirstExistingPath(
            Path.ChangeExtension(normalizedPersonalCertificatePath, ".pem"),
            Path.ChangeExtension(normalizedPersonalCertificatePath, ".key"));
    }

    private static string? ResolveServerCertificateAuthorityPath(string? configuredAuthorityPath)
    {
        var normalizedAuthorityPath = NormalizeValue(configuredAuthorityPath);
        return !string.IsNullOrWhiteSpace(normalizedAuthorityPath) && File.Exists(normalizedAuthorityPath)
            ? normalizedAuthorityPath
            : null;
    }

    private static bool IsExplicitCertificateConfigurationIncomplete(string? certificatePath, string? privateKeyPath)
    {
        if (string.IsNullOrWhiteSpace(certificatePath) || !string.IsNullOrWhiteSpace(privateKeyPath))
        {
            return false;
        }

        var extension = Path.GetExtension(certificatePath);
        return string.Equals(extension, ".crt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".cer", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasCompleteExplicitPemConfiguration(string? certificatePath, string? privateKeyPath)
    {
        if (string.IsNullOrWhiteSpace(certificatePath))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(Coalesce(
            privateKeyPath,
            TryResolveCompanionPrivateKeyPath(certificatePath)));
    }

    private static string? TryResolveCompanionPrivateKeyPath(string? certificatePath)
    {
        var normalizedCertificatePath = NormalizeValue(certificatePath);
        if (string.IsNullOrWhiteSpace(normalizedCertificatePath))
        {
            return null;
        }

        var extension = Path.GetExtension(normalizedCertificatePath);
        if (!string.Equals(extension, ".crt", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(extension, ".cer", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return FindFirstExistingPath(
            Path.ChangeExtension(normalizedCertificatePath, ".pem"),
            Path.ChangeExtension(normalizedCertificatePath, ".key"));
    }

    private static string? FindFirstExistingPath(params string?[] candidatePaths)
    {
        foreach (var candidatePath in candidatePaths)
        {
            var normalizedCandidatePath = NormalizeValue(candidatePath);
            if (!string.IsNullOrWhiteSpace(normalizedCandidatePath) && File.Exists(normalizedCandidatePath))
            {
                return normalizedCandidatePath;
            }
        }

        return null;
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

    private static string? ResolvePythonExecutablePath(
        WaptApplicationSettings configuredSettings,
        WaptAuthenticationMode authenticationMode)
    {
        var normalizedConfiguredPythonExecutablePath = NormalizeValue(configuredSettings.PythonExecutablePath);
        if (authenticationMode != WaptAuthenticationMode.AutomaticFromLocalWapt)
        {
            return normalizedConfiguredPythonExecutablePath;
        }

        return ResolveLocalWaptPythonExecutablePath(normalizedConfiguredPythonExecutablePath);
    }

    private static bool IsGenericPythonCommand(string pythonExecutablePath)
    {
        return string.Equals(pythonExecutablePath, "python", StringComparison.OrdinalIgnoreCase)
            || string.Equals(pythonExecutablePath, "python.exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(pythonExecutablePath, "py", StringComparison.OrdinalIgnoreCase)
            || string.Equals(pythonExecutablePath, "py.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static bool PathsAreEquivalent(string? firstPath, string? secondPath)
    {
        var normalizedFirstPath = NormalizePath(firstPath);
        var normalizedSecondPath = NormalizePath(secondPath);
        return !string.IsNullOrWhiteSpace(normalizedFirstPath)
            && !string.IsNullOrWhiteSpace(normalizedSecondPath)
            && string.Equals(normalizedFirstPath, normalizedSecondPath, StringComparison.OrdinalIgnoreCase);
    }

    private static string? NormalizePath(string? path)
    {
        var normalizedPath = NormalizeValue(path);
        if (string.IsNullOrWhiteSpace(normalizedPath))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(normalizedPath);
        }
        catch
        {
            return normalizedPath;
        }
    }

    private static string? TryReadIniValue(string filePath, params string[] keys)
    {
        try
        {
            foreach (var rawLine in File.ReadLines(filePath))
            {
                var line = rawLine.Trim();
                if (string.IsNullOrWhiteSpace(line)
                    || line.StartsWith(';')
                    || line.StartsWith('#')
                    || line.StartsWith('['))
                {
                    continue;
                }

                var separatorIndex = line.IndexOf('=');
                if (separatorIndex <= 0)
                {
                    continue;
                }

                var key = line[..separatorIndex].Trim();
                if (!keys.Any(candidateKey => string.Equals(candidateKey, key, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                return NormalizeValue(line[(separatorIndex + 1)..]);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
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

    private sealed class InstalledConfiguration
    {
        public string? ServerUrl { get; set; }

        public string? ServerCertificateAuthorityPath { get; set; }

        public string? ClientPkcs12Path { get; set; }

        public string? ClientPkcs12Password { get; set; }

        public string? ClientCertificatePath { get; set; }

        public string? ClientPrivateKeyPath { get; set; }

        public string? ClientPrivateKeyPassword { get; set; }

        public bool HasAnyConnectionSettings()
        {
            return !string.IsNullOrWhiteSpace(ServerUrl)
                || !string.IsNullOrWhiteSpace(ServerCertificateAuthorityPath)
                || !string.IsNullOrWhiteSpace(ClientPkcs12Path)
                || !string.IsNullOrWhiteSpace(ClientCertificatePath)
                || !string.IsNullOrWhiteSpace(ClientPrivateKeyPath);
        }
    }
}