namespace WaptInventory.Core.Services;

public sealed class BridgeExecutionResult<TResponse>
{
    private BridgeExecutionResult(
        bool isSuccess,
        TResponse? payload,
        string standardOutput,
        string standardError,
        int? exitCode,
        TimeSpan duration,
        BridgeExecutionFailureKind failureKind,
        string? failureMessage)
    {
        IsSuccess = isSuccess;
        Payload = payload;
        StandardOutput = standardOutput;
        StandardError = standardError;
        ExitCode = exitCode;
        Duration = duration;
        FailureKind = failureKind;
        FailureMessage = failureMessage;
    }

    public bool IsSuccess { get; }

    public TResponse? Payload { get; }

    public string StandardOutput { get; }

    public string StandardError { get; }

    public int? ExitCode { get; }

    public TimeSpan Duration { get; }

    public BridgeExecutionFailureKind FailureKind { get; }

    public string? FailureMessage { get; }

    public static BridgeExecutionResult<TResponse> Success(
        TResponse payload,
        string standardOutput,
        string standardError,
        int exitCode,
        TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return new BridgeExecutionResult<TResponse>(
            true,
            payload,
            standardOutput,
            standardError,
            exitCode,
            duration,
            BridgeExecutionFailureKind.None,
            null);
    }

    public static BridgeExecutionResult<TResponse> Failure(
        BridgeExecutionFailureKind failureKind,
        string failureMessage,
        string standardOutput,
        string standardError,
        int? exitCode,
        TimeSpan duration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureMessage);

        return new BridgeExecutionResult<TResponse>(
            false,
            default,
            standardOutput,
            standardError,
            exitCode,
            duration,
            failureKind,
            failureMessage);
    }
}