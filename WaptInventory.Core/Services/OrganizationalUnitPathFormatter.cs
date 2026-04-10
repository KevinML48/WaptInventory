namespace WaptInventory.Core.Services;

public static class OrganizationalUnitPathFormatter
{
    public const string UnclassifiedLabel = "Non classe";

    public static string BuildDisplayPath(string? organizationalUnit, string? distinguishedName)
    {
        var segments = ParseSegments(organizationalUnit, distinguishedName);
        return segments.Count == 0 ? UnclassifiedLabel : string.Join(" > ", segments);
    }

    public static IReadOnlyList<string> ParseSegments(string? organizationalUnit, string? distinguishedName)
    {
        var segments = TryParseDirectoryPath(organizationalUnit);
        if (segments.Count > 0)
        {
            return segments;
        }

        return TryParseDirectoryPath(distinguishedName);
    }

    private static IReadOnlyList<string> TryParseDirectoryPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        var rawValue = value.Trim();
        var rawSegments = rawValue.Contains(',', StringComparison.Ordinal)
            ? rawValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : rawValue.Split('_', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var organizationalUnits = new List<string>();

        foreach (var rawSegment in rawSegments)
        {
            var separatorIndex = rawSegment.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = rawSegment[..separatorIndex].Trim();
            if (!key.Equals("OU", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var label = NormalizeLabel(rawSegment[(separatorIndex + 1)..]);
            if (!string.IsNullOrWhiteSpace(label))
            {
                organizationalUnits.Add(label);
            }
        }

        if (organizationalUnits.Count == 0)
        {
            return Array.Empty<string>();
        }

        organizationalUnits.Reverse();
        return organizationalUnits;
    }

    private static string? NormalizeLabel(string value)
    {
        var normalized = value.Trim()
            .Replace("~", ", ", StringComparison.Ordinal)
            .Replace("/", " / ", StringComparison.Ordinal);

        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }
}