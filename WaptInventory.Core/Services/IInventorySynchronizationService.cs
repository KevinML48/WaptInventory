namespace WaptInventory.Core.Services;

public interface IInventorySynchronizationService
{
    Task<InventorySynchronizationResult> SynchronizeAsync(
        IProgress<InventorySynchronizationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<InventorySynchronizationResult> SynchronizeMachinesOnlyAsync(
        IProgress<InventorySynchronizationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<InventorySynchronizationResult> SynchronizeSampleAsync(
        IProgress<InventorySynchronizationProgress>? progress = null,
        CancellationToken cancellationToken = default);
}