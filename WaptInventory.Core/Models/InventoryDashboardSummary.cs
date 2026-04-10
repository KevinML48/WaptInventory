namespace WaptInventory.Core.Models;

public sealed class InventoryDashboardSummary
{
    public int MachineCount { get; init; }

    public int PackageCount { get; init; }

    public int InstallationCount { get; init; }
}