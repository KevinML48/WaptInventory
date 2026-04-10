namespace WaptInventory.Desktop.Models;

public sealed class MachinePackageItem
{
    public Guid PackageId { get; init; }

    public string PackageName { get; init; } = string.Empty;

    public string Identifier { get; init; } = string.Empty;

    public string? RepositoryVersion { get; init; }

    public string InstalledVersion { get; init; } = string.Empty;

    public DateTimeOffset LastReportedAtUtc { get; init; }

    public string RepositoryVersionDisplay => string.IsNullOrWhiteSpace(RepositoryVersion) ? "-" : RepositoryVersion;
}