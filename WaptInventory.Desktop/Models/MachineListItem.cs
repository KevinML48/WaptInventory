namespace WaptInventory.Desktop.Models;

public sealed class MachineListItem
{
    public Guid MachineId { get; init; }

    public string Name { get; init; } = string.Empty;

    public string FullyQualifiedDomainName { get; init; } = string.Empty;

    public string Site { get; init; } = string.Empty;

    public string OrganizationalUnitPath { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public DateTimeOffset? LastContactAtUtc { get; init; }

    public int PackageCount { get; init; }
}