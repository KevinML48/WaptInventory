using WaptInventory.Core.Services;

namespace WaptInventory.Core.Models;

public sealed class MachineOverview
{
    public Guid MachineId { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? FullyQualifiedDomainName { get; init; }

    public string? Site { get; init; }

    public string? OrganizationalUnit { get; init; }

    public string? DirectoryDistinguishedName { get; init; }

    public string? Status { get; init; }

    public DateTimeOffset? LastContactAtUtc { get; init; }

    public int PackageCount { get; init; }

    public string OrganizationalUnitDisplayPath => OrganizationalUnitPathFormatter.BuildDisplayPath(OrganizationalUnit, DirectoryDistinguishedName);
}