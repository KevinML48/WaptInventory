namespace WaptInventory.Core.Services;

public sealed class WaptConnectionTestResult
{
    private WaptConnectionTestResult(
        bool isSuccess,
        string userMessage,
        int sampledMachineCount,
        BridgeExecutionFailureKind failureKind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userMessage);

        IsSuccess = isSuccess;
        UserMessage = userMessage;
        SampledMachineCount = sampledMachineCount;
        FailureKind = failureKind;
    }

    public bool IsSuccess { get; }

    public string UserMessage { get; }

    public int SampledMachineCount { get; }

    public BridgeExecutionFailureKind FailureKind { get; }

    public static WaptConnectionTestResult Success(int sampledMachineCount)
    {
        var userMessage = sampledMachineCount > 0
            ? $"Connexion valide. L'application peut acceder au serveur WAPT avec cette configuration. Un echantillon de {sampledMachineCount} machine(s) a ete lu."
            : "Connexion valide. L'application peut acceder au serveur WAPT avec cette configuration.";

        return new WaptConnectionTestResult(true, userMessage, sampledMachineCount, BridgeExecutionFailureKind.None);
    }

    public static WaptConnectionTestResult Failure(
        BridgeExecutionFailureKind failureKind,
        string userMessage)
    {
        return new WaptConnectionTestResult(false, userMessage, 0, failureKind);
    }
}