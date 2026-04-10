namespace WaptInventory.Desktop.Models;

public sealed class MachineListItem
{
    public Guid MachineId { get; init; }

    public string Name { get; init; } = string.Empty;

    public DateTimeOffset? LastContactAtUtc { get; init; }

    public int PackageCount { get; init; }
}