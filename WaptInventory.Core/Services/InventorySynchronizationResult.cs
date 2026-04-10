namespace WaptInventory.Core.Services;

public sealed class InventorySynchronizationResult
{
    private InventorySynchronizationResult(
        Guid syncHistoryId,
        InventorySynchronizationState state,
        string message,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc,
        int machinesProcessedCount,
        int packagesProcessedCount,
        int ignoredMachinesCount,
        int ignoredPackagesCount,
        int anomaliesCount)
    {
        SyncHistoryId = syncHistoryId;
        State = state;
        Message = message;
        StartedAtUtc = startedAtUtc;
        CompletedAtUtc = completedAtUtc;
        MachinesProcessedCount = machinesProcessedCount;
        PackagesProcessedCount = packagesProcessedCount;
        IgnoredMachinesCount = ignoredMachinesCount;
        IgnoredPackagesCount = ignoredPackagesCount;
        AnomaliesCount = anomaliesCount;
    }

    public Guid SyncHistoryId { get; }

    public InventorySynchronizationState State { get; }

    public string Message { get; }

    public DateTimeOffset StartedAtUtc { get; }

    public DateTimeOffset CompletedAtUtc { get; }

    public int MachinesProcessedCount { get; }

    public int PackagesProcessedCount { get; }

    public int IgnoredMachinesCount { get; }

    public int IgnoredPackagesCount { get; }

    public int AnomaliesCount { get; }

    public int IgnoredElementsCount => IgnoredMachinesCount + IgnoredPackagesCount;

    public bool IsSuccess => State is InventorySynchronizationState.Success or InventorySynchronizationState.Warning;

    public static InventorySynchronizationResult Create(
        Guid syncHistoryId,
        InventorySynchronizationState state,
        string message,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc,
        int machinesProcessedCount,
        int packagesProcessedCount,
        int ignoredMachinesCount = 0,
        int ignoredPackagesCount = 0,
        int anomaliesCount = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        return new InventorySynchronizationResult(
            syncHistoryId,
            state,
            message,
            startedAtUtc,
            completedAtUtc,
            machinesProcessedCount,
            packagesProcessedCount,
            ignoredMachinesCount,
            ignoredPackagesCount,
            anomaliesCount);
    }
}