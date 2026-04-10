namespace WaptInventory.Core.Services;

public static class WaptBridgeFailureClassifier
{
    public static WaptBridgeFailureClassification Classify(
        BridgeExecutionFailureKind failureKind,
        string? failureMessage,
        string? standardError)
    {
        if (failureKind == BridgeExecutionFailureKind.Cancelled)
        {
            return WaptBridgeFailureClassification.None;
        }

        var lookupText = BuildLookupText(failureMessage, standardError);
        if (string.IsNullOrWhiteSpace(lookupText))
        {
            return WaptBridgeFailureClassification.None;
        }

        if (ContainsAny(
                lookupText,
                "error_code=local_wapt_private_key_secret_required",
                "local wapt private key secret is required",
                "local wapt private key requires a password",
                "private key is encrypted, but no password"))
        {
            return WaptBridgeFailureClassification.LocalWaptPrivateKeySecretRequired;
        }

        if (ContainsAny(
                lookupText,
                "error_code=local_wapt_private_key_secret_invalid",
                "local wapt private key secret was rejected")
            || (ContainsAny(lookupText, "local wapt", "private key")
                && ContainsAny(
                    lookupText,
                    "bad decrypt",
                    "bad password read",
                    "invalid password",
                    "pass phrase")))
        {
            return WaptBridgeFailureClassification.LocalWaptPrivateKeySecretInvalid;
        }

        if (ContainsAny(
                lookupText,
                "error_code=local_wapt_admin_credentials_required",
                "local wapt admin credentials are required",
                "local wapt server api requires additional admin credentials"))
        {
            return WaptBridgeFailureClassification.LocalWaptAdminCredentialsRequired;
        }

        if (ContainsAny(
                lookupText,
                "error_code=local_wapt_admin_credentials_invalid",
                "local wapt admin credentials were rejected"))
        {
            return WaptBridgeFailureClassification.LocalWaptAdminCredentialsInvalid;
        }

        if (ContainsAny(
                lookupText,
                "error_code=local_wapt_client_certificate_refused",
                "local wapt client certificate was refused",
                "local wapt profile could not authenticate"))
        {
            return WaptBridgeFailureClassification.LocalWaptClientCertificateRejected;
        }

        return WaptBridgeFailureClassification.None;
    }

    private static string? BuildLookupText(string? failureMessage, string? standardError)
    {
        var lines = new[]
        {
            NormalizeDiagnosticText(standardError),
            NormalizeDiagnosticText(failureMessage),
        };

        var combinedMessage = string.Join(' ', lines.Where(line => !string.IsNullOrWhiteSpace(line)));
        return string.IsNullOrWhiteSpace(combinedMessage)
            ? null
            : combinedMessage;
    }

    private static string? NormalizeDiagnosticText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalizedLines = value
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(RemoveLogPrefix)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();

        return normalizedLines.Length == 0
            ? null
            : string.Join(' ', normalizedLines);
    }

    private static string RemoveLogPrefix(string value)
    {
        if (value.StartsWith("[error]", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("[warn]", StringComparison.OrdinalIgnoreCase))
        {
            return value[7..].Trim();
        }

        return value;
    }

    private static bool ContainsAny(string value, params string[] fragments)
    {
        return fragments.Any(fragment => value.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }
}