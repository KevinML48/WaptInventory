using System.IO;

namespace WaptInventory.Core.Settings;

public static class WaptApplicationSettingsValidator
{
    public static void Validate(WaptApplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var authenticationMode = WaptAuthenticationModeResolver.Resolve(settings);

        if (settings.TimeoutSeconds <= 0)
        {
            throw new InvalidOperationException("Le timeout doit etre un entier strictement positif.");
        }

        if (!string.IsNullOrWhiteSpace(settings.WaptServerUrl)
            && (!Uri.TryCreate(settings.WaptServerUrl, UriKind.Absolute, out var serverUri)
                || (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new InvalidOperationException("L'URL du serveur WAPT doit etre une URL absolue en http:// ou https://.");
        }

        if (!string.IsNullOrEmpty(settings.ClientPkcs12Password)
            && string.IsNullOrWhiteSpace(settings.ClientPkcs12Path))
        {
            throw new InvalidOperationException("Le mot de passe du certificat PKCS#12 ne peut pas etre renseigne sans fichier .p12 ou .pfx associe.");
        }

        if (!string.IsNullOrWhiteSpace(settings.ClientPkcs12Path))
        {
            var extension = Path.GetExtension(settings.ClientPkcs12Path);
            if (!string.Equals(extension, ".p12", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".pfx", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Le certificat client PKCS#12 doit pointer vers un fichier .p12 ou .pfx.");
            }
        }

        if (!string.IsNullOrWhiteSpace(settings.ClientPrivateKeyPath)
            && string.IsNullOrWhiteSpace(settings.ClientCertificatePath))
        {
            throw new InvalidOperationException("La cle privee ne peut pas etre renseignee sans certificat client associe.");
        }

        if (authenticationMode == WaptAuthenticationMode.UserNamePassword)
        {
            if (string.IsNullOrWhiteSpace(settings.UserName))
            {
                throw new InvalidOperationException("Le mode identifiant / mot de passe exige un identifiant WAPT.");
            }

            if (string.IsNullOrEmpty(settings.ConnectionPassword))
            {
                throw new InvalidOperationException("Le mode identifiant / mot de passe exige un mot de passe WAPT.");
            }
        }

        if (authenticationMode == WaptAuthenticationMode.AutomaticFromLocalWapt)
        {
            var hasUserName = !string.IsNullOrWhiteSpace(settings.UserName);
            var hasPassword = !string.IsNullOrEmpty(settings.ConnectionPassword);
            if (hasUserName != hasPassword)
            {
                throw new InvalidOperationException("En mode WAPT local, l'identifiant admin WAPT et le mot de passe serveur doivent etre renseignes ensemble.");
            }
        }

        if (authenticationMode == WaptAuthenticationMode.ClientCertificate
            && string.IsNullOrWhiteSpace(settings.ClientPkcs12Path)
            && !HasCompletePemConfiguration(settings))
        {
            throw new InvalidOperationException("Le mode certificat client exige un fichier PKCS#12 ou un couple certificat + cle privee complet.");
        }

        if (UsesRealPythonBridge(settings)
            && !HasDryRunArgument(settings.BridgeArguments)
            && string.IsNullOrWhiteSpace(settings.WaptServerUrl))
        {
            throw new InvalidOperationException("L'URL du serveur WAPT est requise pour le bridge reel, sauf utilisation explicite de --dry-run.");
        }

        _ = WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings);
    }

    private static bool UsesRealPythonBridge(WaptApplicationSettings settings)
    {
        var scriptPath = settings.BridgeScriptPath;
        return !string.IsNullOrWhiteSpace(scriptPath)
            && string.Equals(Path.GetFileName(scriptPath), "wapt_inventory_bridge.py", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasDryRunArgument(string? bridgeArguments)
    {
        return WaptBridgeExecutionRequestFactory.ParseBridgeArguments(bridgeArguments)
            .Any(argument => string.Equals(argument, "--dry-run", StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasCompletePemConfiguration(WaptApplicationSettings settings)
    {
        return !string.IsNullOrWhiteSpace(settings.ClientCertificatePath)
            && !string.IsNullOrWhiteSpace(settings.ClientPrivateKeyPath);
    }
}