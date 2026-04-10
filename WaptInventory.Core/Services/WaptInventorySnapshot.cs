using System.Text.Json.Serialization;

namespace WaptInventory.Core.Services;

public sealed class WaptInventorySnapshot
{
    public const string CurrentContractVersion = "1.0";

    [JsonPropertyName("contractVersion")]
    public string? ContractVersion { get; init; }

    [JsonPropertyName("generatedAtUtc")]
    [JsonConverter(typeof(LenientNullableDateTimeOffsetJsonConverter))]
    public DateTimeOffset? GeneratedAtUtc { get; init; }

    [JsonRequired]
    [JsonPropertyName("machines")]
    public IReadOnlyList<WaptMachineSnapshot> Machines { get; init; } = Array.Empty<WaptMachineSnapshot>();
}

public sealed class WaptMachineSnapshot
{
    [JsonPropertyName("hostname")]
    public string Hostname { get; init; } = string.Empty;

    [JsonPropertyName("fullyQualifiedDomainName")]
    public string? FullyQualifiedDomainName { get; init; }

    [JsonPropertyName("waptHostId")]
    public string? WaptHostId { get; init; }

    [JsonPropertyName("operatingSystem")]
    public string? OperatingSystem { get; init; }

    [JsonPropertyName("ipAddress")]
    public string? IpAddress { get; init; }

    [JsonPropertyName("site")]
    public string? Site { get; init; }

    [JsonPropertyName("organizationalUnit")]
    public string? OrganizationalUnit { get; init; }

    [JsonPropertyName("directoryDistinguishedName")]
    public string? DirectoryDistinguishedName { get; init; }

    [JsonPropertyName("status")]
    public string? Status { get; init; }

    [JsonPropertyName("lastContactAtUtc")]
    [JsonConverter(typeof(LenientNullableDateTimeOffsetJsonConverter))]
    public DateTimeOffset? LastContactAtUtc { get; init; }

    [JsonRequired]
    [JsonPropertyName("packages")]
    public IReadOnlyList<WaptPackageSnapshot> Packages { get; init; } = Array.Empty<WaptPackageSnapshot>();
}

public sealed class WaptPackageSnapshot
{
    [JsonPropertyName("identifier")]
    public string Identifier { get; init; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    [JsonPropertyName("repositoryVersion")]
    public string? RepositoryVersion { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("installedVersion")]
    public string? InstalledVersion { get; init; }

    [JsonPropertyName("lastReportedAtUtc")]
    [JsonConverter(typeof(LenientNullableDateTimeOffsetJsonConverter))]
    public DateTimeOffset? LastReportedAtUtc { get; init; }
}