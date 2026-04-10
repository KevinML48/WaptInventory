namespace WaptInventory.Core.Models;

public sealed class SyncHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    public string Status { get; set; } = string.Empty;

    public int MachinesProcessedCount { get; set; }

    public int PackagesProcessedCount { get; set; }

    public int IgnoredElementsCount { get; set; }

    public int AnomaliesCount { get; set; }

    public string? ErrorMessage { get; set; }
}