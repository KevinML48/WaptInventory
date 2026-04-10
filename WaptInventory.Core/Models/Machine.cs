namespace WaptInventory.Core.Models;

public sealed class Machine
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Hostname { get; set; } = string.Empty;

    public string? FullyQualifiedDomainName { get; set; }

    public string? WaptHostId { get; set; }

    public string? OperatingSystem { get; set; }

    public string? IpAddress { get; set; }

    public string? Site { get; set; }

    public string? OrganizationalUnit { get; set; }

    public string? DirectoryDistinguishedName { get; set; }

    public string? Status { get; set; }

    public DateTimeOffset? LastSeenAtUtc { get; set; }

    public ICollection<MachinePackage> MachinePackages { get; } = new List<MachinePackage>();
}