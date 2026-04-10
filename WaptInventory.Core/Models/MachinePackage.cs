namespace WaptInventory.Core.Models;

public sealed class MachinePackage
{
    public Guid MachineId { get; set; }

    public Guid PackageId { get; set; }

    public string InstalledVersion { get; set; } = string.Empty;

    public DateTimeOffset LastReportedAtUtc { get; set; }

    public Machine Machine { get; set; } = null!;

    public Package Package { get; set; } = null!;
}