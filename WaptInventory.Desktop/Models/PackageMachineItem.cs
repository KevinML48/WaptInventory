namespace WaptInventory.Desktop.Models;

public sealed class PackageMachineItem
{
    public Guid MachineId { get; init; }

    public string MachineName { get; init; } = string.Empty;

    public string InstalledVersion { get; init; } = string.Empty;

    public DateTimeOffset LastReportedAtUtc { get; init; }
}