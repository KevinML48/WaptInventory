using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;

namespace WaptInventory.Infrastructure.Services;

public sealed class WaptConnectionTestService : IWaptConnectionTestService
{
    private readonly IWaptBridgeExecutionService _bridgeExecutionService;

    public WaptConnectionTestService(IWaptBridgeExecutionService bridgeExecutionService)
    {
        _bridgeExecutionService = bridgeExecutionService ?? throw new ArgumentNullException(nameof(bridgeExecutionService));
    }

    public async Task<WaptConnectionTestResult> TestConnectionAsync(
        WaptApplicationSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            var effectiveSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(settings);
            ValidateEffectiveSettings(effectiveSettings);

            var bridgeResult = await _bridgeExecutionService.RunJsonAsync<WaptInventorySnapshot>(
                BuildConnectionTestSettings(effectiveSettings),
                "le test de connexion",
                cancellationToken);

            if (bridgeResult.IsSuccess && bridgeResult.Payload is not null)
            {
                return WaptConnectionTestResult.Success(bridgeResult.Payload.Machines.Count);
            }

            return WaptConnectionTestResult.Failure(
                bridgeResult.FailureKind,
                BuildFailureMessage(bridgeResult));
        }
        catch (OperationCanceledException)
        {
            return WaptConnectionTestResult.Failure(
                BridgeExecutionFailureKind.Cancelled,
                "Le test de connexion a ete annule.");
        }
        catch (Exception exception) when (IsUserValidationException(exception))
        {
            return WaptConnectionTestResult.Failure(
                BridgeExecutionFailureKind.StartFailed,
                BuildConfigurationIssueMessage(exception));
        }
    }

    private static void ValidateEffectiveSettings(WaptApplicationSettings effectiveSettings)
    {
        if (effectiveSettings.TimeoutSeconds <= 0)
        {
            throw new InvalidOperationException("Le timeout doit etre un entier strictement positif.");
        }

        WaptApplicationSettingsValidator.Validate(effectiveSettings);
    }

    private static string BuildConfigurationIssueMessage(Exception exception)
    {
        return exception.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase)
            && exception.Message.Contains("strictement positif", StringComparison.OrdinalIgnoreCase)
            ? "Le timeout doit etre un entier strictement positif."
            : WaptBridgeUserDiagnosticMessageBuilder.BuildConfigurationIssueMessage(exception);
    }

    private static string BuildFailureMessage(BridgeExecutionResult<WaptInventorySnapshot> bridgeResult)
    {
        if (bridgeResult.FailureKind == BridgeExecutionFailureKind.Cancelled)
        {
            return "Le test de connexion a ete annule.";
        }

        return WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            bridgeResult.FailureKind,
            bridgeResult.FailureMessage,
            bridgeResult.StandardError);
    }

    private static WaptApplicationSettings BuildConnectionTestSettings(WaptApplicationSettings applicationSettings)
    {
        ArgumentNullException.ThrowIfNull(applicationSettings);

        var bridgeArguments = applicationSettings.BridgeArguments;
        if (string.IsNullOrWhiteSpace(bridgeArguments))
        {
            bridgeArguments = "--configuration-test";
        }
        else if (!WaptBridgeExecutionRequestFactory.ParseBridgeArguments(bridgeArguments)
            .Any(argument => string.Equals(argument, "--configuration-test", StringComparison.OrdinalIgnoreCase)))
        {
            bridgeArguments = bridgeArguments.Trim() + " --configuration-test";
        }

        return new WaptApplicationSettings
        {
            AuthenticationMode = applicationSettings.AuthenticationMode,
            BridgeExecutablePath = applicationSettings.BridgeExecutablePath,
            BridgeScriptPath = applicationSettings.BridgeScriptPath,
            PythonExecutablePath = applicationSettings.PythonExecutablePath,
            ClientPkcs12Path = applicationSettings.ClientPkcs12Path,
            ClientPkcs12Password = applicationSettings.ClientPkcs12Password,
            ClientCertificatePath = applicationSettings.ClientCertificatePath,
            ClientPrivateKeyPath = applicationSettings.ClientPrivateKeyPath,
            ServerCertificateAuthorityPath = applicationSettings.ServerCertificateAuthorityPath,
            VerifySsl = applicationSettings.VerifySsl,
            WaptServerUrl = applicationSettings.WaptServerUrl,
            ConnectionProfileName = applicationSettings.ConnectionProfileName,
            UserName = applicationSettings.UserName,
            ConnectionPassword = applicationSettings.ConnectionPassword,
            BridgeArguments = bridgeArguments,
            WorkingDirectory = applicationSettings.WorkingDirectory,
            TimeoutSeconds = applicationSettings.TimeoutSeconds,
        };
    }

    private static bool IsUserValidationException(Exception exception)
    {
        return exception is InvalidOperationException or ArgumentException or ArgumentOutOfRangeException or FormatException;
    }
}