using WaptInventory.Core.Settings;

namespace WaptInventory.Core.Services;

public interface IWaptBridgeExecutionService
{
    Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(
        WaptApplicationSettings settings,
        string operationLabel,
        CancellationToken cancellationToken = default);
}