namespace WaptInventory.Core.Models;

public sealed class PackageOverview
{
    public Guid PackageId { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Identifier { get; init; } = string.Empty;

    public string? RepositoryVersion { get; init; }

    public int MachineCount { get; init; }

    public DateTimeOffset? LastPresenceAtUtc { get; init; }
}