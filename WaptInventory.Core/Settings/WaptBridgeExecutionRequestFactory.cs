using System.Text;
using WaptInventory.Core.Services;

namespace WaptInventory.Core.Settings;

public static class WaptBridgeExecutionRequestFactory
{
    private const string DefaultConnectionPasswordEnvironmentVariableName = "WAPT_PASSWORD";

    public static BridgeExecutionRequest CreateExecutionRequest(WaptApplicationSettings runtimeSettings)
    {
        return CreateExecutionRequest(runtimeSettings, null);
    }

    public static BridgeExecutionRequest CreateExecutionRequest(
        WaptApplicationSettings runtimeSettings,
        string? localWaptPrivateKeySecret)
    {
        ArgumentNullException.ThrowIfNull(runtimeSettings);

        var effectiveRuntimeSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(runtimeSettings);
        var authenticationMode = WaptAuthenticationModeResolver.Resolve(runtimeSettings);
        var clientPkcs12Password = WaptInstalledConfigurationResolver.ResolveClientPkcs12Password(runtimeSettings);
        var clientPrivateKeyPassword = WaptInstalledConfigurationResolver.ResolveClientPrivateKeyPassword(runtimeSettings);
        var bridgeArguments = ParseBridgeArguments(effectiveRuntimeSettings.BridgeArguments);

        var commandSettings = new WaptBridgeCommandSettings
        {
            ExecutablePath = effectiveRuntimeSettings.BridgeExecutablePath,
            PythonExecutablePath = string.IsNullOrWhiteSpace(effectiveRuntimeSettings.PythonExecutablePath)
                ? "python.exe"
                : effectiveRuntimeSettings.PythonExecutablePath,
            ScriptPath = effectiveRuntimeSettings.BridgeScriptPath,
            Arguments = bridgeArguments,
            WorkingDirectory = string.IsNullOrWhiteSpace(effectiveRuntimeSettings.WorkingDirectory)
                ? null
                : effectiveRuntimeSettings.WorkingDirectory,
            Timeout = TimeSpan.FromSeconds(effectiveRuntimeSettings.TimeoutSeconds > 0 ? effectiveRuntimeSettings.TimeoutSeconds : 90),
        };

        return commandSettings.CreateExecutionRequest(CreateEnvironmentVariables(
            effectiveRuntimeSettings,
            authenticationMode,
            clientPkcs12Password,
            clientPrivateKeyPassword,
            bridgeArguments,
            localWaptPrivateKeySecret));
    }

    public static string[] ParseBridgeArguments(string? bridgeArguments)
    {
        if (string.IsNullOrWhiteSpace(bridgeArguments))
        {
            return Array.Empty<string>();
        }

        var arguments = new List<string>();
        var currentArgument = new StringBuilder();
        var isInsideQuotes = false;

        foreach (var character in bridgeArguments)
        {
            if (character == '"')
            {
                isInsideQuotes = !isInsideQuotes;
                continue;
            }

            if (!isInsideQuotes && (char.IsWhiteSpace(character) || character == ';'))
            {
                AddArgument(arguments, currentArgument);
                continue;
            }

            currentArgument.Append(character);
        }

        if (isInsideQuotes)
        {
            throw new InvalidOperationException("Les arguments du bridge contiennent un guillemet non ferme.");
        }

        AddArgument(arguments, currentArgument);
        return arguments.ToArray();
    }

    private static IReadOnlyDictionary<string, string> CreateEnvironmentVariables(
        WaptApplicationSettings runtimeSettings,
        WaptAuthenticationMode authenticationMode,
        string? clientPkcs12Password,
        string? clientPrivateKeyPassword,
        IReadOnlyList<string> bridgeArguments,
        string? localWaptPrivateKeySecret)
    {
        var environmentVariables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [WaptBridgeEnvironmentVariables.AuthenticationMode] = authenticationMode.ToString(),
            [WaptBridgeEnvironmentVariables.TimeoutSeconds] = (runtimeSettings.TimeoutSeconds > 0 ? runtimeSettings.TimeoutSeconds : 90).ToString(),
            [WaptBridgeEnvironmentVariables.VerifySsl] = runtimeSettings.VerifySsl ? "true" : "false",
        };

        AddEnvironmentVariable(
            environmentVariables,
            WaptBridgeEnvironmentVariables.RuntimeDirectory,
            WaptInstalledConfigurationResolver.ResolveLocalWaptRuntimeDirectory());

        if (authenticationMode == WaptAuthenticationMode.AutomaticFromLocalWapt)
        {
            AddEnvironmentVariable(
                environmentVariables,
                WaptBridgeEnvironmentVariables.ConfigPath,
                WaptInstalledConfigurationResolver.ResolveLocalWaptConfigPath());
            AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.UserName, runtimeSettings.UserName);
            AddSecretEnvironmentVariable(
                environmentVariables,
                ResolveConnectionPasswordEnvironmentVariableName(bridgeArguments),
                runtimeSettings.ConnectionPassword);
            AddSecretEnvironmentVariable(
                environmentVariables,
                WaptBridgeEnvironmentVariables.LocalPrivateKeySecret,
                localWaptPrivateKeySecret);

            return environmentVariables;
        }

        AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ServerUrl, runtimeSettings.WaptServerUrl);
        AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ServerCertificateAuthorityPath, runtimeSettings.ServerCertificateAuthorityPath);

        if (authenticationMode == WaptAuthenticationMode.UserNamePassword)
        {
            AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.UserName, runtimeSettings.UserName);
            AddSecretEnvironmentVariable(
                environmentVariables,
                ResolveConnectionPasswordEnvironmentVariableName(bridgeArguments),
                runtimeSettings.ConnectionPassword);

            return environmentVariables;
        }

        if (authenticationMode == WaptAuthenticationMode.ClientCertificate)
        {
            AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPkcs12Path, runtimeSettings.ClientPkcs12Path);
            AddSecretEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPkcs12Password, clientPkcs12Password);
            AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientCertificatePath, runtimeSettings.ClientCertificatePath);
            AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPrivateKeyPath, runtimeSettings.ClientPrivateKeyPath);
            AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPrivateKeyPassword, clientPrivateKeyPassword);

            return environmentVariables;
        }

        AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.UserName, runtimeSettings.UserName);
        AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPkcs12Path, runtimeSettings.ClientPkcs12Path);
        AddSecretEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPkcs12Password, clientPkcs12Password);
        AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientCertificatePath, runtimeSettings.ClientCertificatePath);
        AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPrivateKeyPath, runtimeSettings.ClientPrivateKeyPath);
        AddEnvironmentVariable(environmentVariables, WaptBridgeEnvironmentVariables.ClientPrivateKeyPassword, clientPrivateKeyPassword);
        AddSecretEnvironmentVariable(
            environmentVariables,
            ResolveConnectionPasswordEnvironmentVariableName(bridgeArguments),
            runtimeSettings.ConnectionPassword);

        return environmentVariables;
    }

    private static void AddEnvironmentVariable(IDictionary<string, string> environmentVariables, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            environmentVariables[key] = value.Trim();
        }
    }

    private static void AddSecretEnvironmentVariable(IDictionary<string, string> environmentVariables, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrEmpty(value))
        {
            environmentVariables[key.Trim()] = value;
        }
    }

    private static string ResolveConnectionPasswordEnvironmentVariableName(IReadOnlyList<string> bridgeArguments)
    {
        for (var index = 0; index < bridgeArguments.Count; index++)
        {
            var argument = bridgeArguments[index];

            if (argument.StartsWith("--password-env=", StringComparison.OrdinalIgnoreCase))
            {
                var inlineValue = NormalizeArgumentValue(argument[("--password-env=".Length)..]);
                if (inlineValue is not null)
                {
                    return inlineValue;
                }
            }

            if (!string.Equals(argument, "--password-env", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (index + 1 >= bridgeArguments.Count)
            {
                break;
            }

            var nextArgument = NormalizeArgumentValue(bridgeArguments[index + 1]);
            if (nextArgument is not null && !nextArgument.StartsWith("--", StringComparison.Ordinal))
            {
                return nextArgument;
            }

            break;
        }

        return DefaultConnectionPasswordEnvironmentVariableName;
    }

    private static string? NormalizeArgumentValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static void AddArgument(ICollection<string> arguments, StringBuilder currentArgument)
    {
        if (currentArgument.Length == 0)
        {
            return;
        }

        arguments.Add(currentArgument.ToString());
        currentArgument.Clear();
    }
}