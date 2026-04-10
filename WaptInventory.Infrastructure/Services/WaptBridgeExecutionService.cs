using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;

namespace WaptInventory.Infrastructure.Services;

public sealed class WaptBridgeExecutionService : IWaptBridgeExecutionService
{
    private const int MaxPromptAttempts = 2;
    private const string PromptCancelledFailureMessage = "The local WAPT private key secret prompt was cancelled by the user.";

    private readonly IBridgeRunner _bridgeRunner;
    private readonly ILocalWaptPrivateKeySecretProvider _localWaptPrivateKeySecretProvider;

    public WaptBridgeExecutionService(
        IBridgeRunner bridgeRunner,
        ILocalWaptPrivateKeySecretProvider localWaptPrivateKeySecretProvider)
    {
        _bridgeRunner = bridgeRunner ?? throw new ArgumentNullException(nameof(bridgeRunner));
        _localWaptPrivateKeySecretProvider = localWaptPrivateKeySecretProvider ?? throw new ArgumentNullException(nameof(localWaptPrivateKeySecretProvider));
    }

    public async Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(
        WaptApplicationSettings settings,
        string operationLabel,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var authenticationMode = WaptAuthenticationModeResolver.Resolve(settings);
        if (authenticationMode != WaptAuthenticationMode.AutomaticFromLocalWapt)
        {
            return await _bridgeRunner.RunJsonAsync<TResponse>(
                WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings),
                cancellationToken);
        }

        var localSecret = _localWaptPrivateKeySecretProvider.GetCurrentSecret();
        var promptAttempts = 0;

        while (true)
        {
            var request = WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings, localSecret);
            var bridgeResult = await _bridgeRunner.RunJsonAsync<TResponse>(request, cancellationToken);
            if (bridgeResult.IsSuccess || promptAttempts >= MaxPromptAttempts)
            {
                return bridgeResult;
            }

            var failureClassification = WaptBridgeFailureClassifier.Classify(
                bridgeResult.FailureKind,
                bridgeResult.FailureMessage,
                bridgeResult.StandardError);

            if (failureClassification is not (
                WaptBridgeFailureClassification.LocalWaptPrivateKeySecretRequired
                or WaptBridgeFailureClassification.LocalWaptPrivateKeySecretInvalid))
            {
                return bridgeResult;
            }

            if (failureClassification == WaptBridgeFailureClassification.LocalWaptPrivateKeySecretInvalid
                || !string.IsNullOrEmpty(localSecret))
            {
                _localWaptPrivateKeySecretProvider.ForgetCurrentSecret();
            }

            var promptResult = await _localWaptPrivateKeySecretProvider.PromptAsync(
                new LocalWaptPrivateKeySecretPromptRequest(
                    failureClassification == WaptBridgeFailureClassification.LocalWaptPrivateKeySecretInvalid
                        ? LocalWaptPrivateKeySecretPromptReason.InvalidSecret
                        : LocalWaptPrivateKeySecretPromptReason.SecretRequired,
                    NormalizeOperationLabel(operationLabel)),
                cancellationToken);

            if (!promptResult.IsConfirmed || string.IsNullOrEmpty(promptResult.Secret))
            {
                return BridgeExecutionResult<TResponse>.Failure(
                    BridgeExecutionFailureKind.Cancelled,
                    PromptCancelledFailureMessage,
                    bridgeResult.StandardOutput,
                    bridgeResult.StandardError,
                    bridgeResult.ExitCode,
                    bridgeResult.Duration);
            }

            localSecret = promptResult.Secret;
            promptAttempts++;
        }
    }

    private static string NormalizeOperationLabel(string? operationLabel)
    {
        return string.IsNullOrWhiteSpace(operationLabel)
            ? "cette operation"
            : operationLabel.Trim();
    }
}