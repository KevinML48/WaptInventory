namespace WaptInventory.Core.Services;

public enum BridgeExecutionFailureKind
{
    None = 0,
    StartFailed,
    Timeout,
    ProcessFailed,
    NoOutput,
    InvalidJson,
    Cancelled,
    UnexpectedError,
}