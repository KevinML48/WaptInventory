namespace WaptInventory.Core.Services;

public interface IBridgeRunner
{
    Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(
        BridgeExecutionRequest request,
        CancellationToken cancellationToken = default);
}