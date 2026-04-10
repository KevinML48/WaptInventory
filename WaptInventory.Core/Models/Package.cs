namespace WaptInventory.Core.Models;

public sealed class Package
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Identifier { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public string? RepositoryVersion { get; set; }

    public string? Description { get; set; }

    public DateTimeOffset? LastSeenAtUtc { get; set; }

    public ICollection<MachinePackage> MachinePackages { get; } = new List<MachinePackage>();
}