namespace WaptInventory.Core.Services;

public static class WaptBridgeUserDiagnosticMessageBuilder
{
    private const string LocalWaptAdminCredentialsRequiredMessage = "Le profil WAPT local a bien ete trouve sur ce poste et la cle privee locale a bien ete deverrouillee, mais l'API du serveur WAPT demande en plus un identifiant admin WAPT et son mot de passe. Renseignez ces identifiants dans le mode WAPT local puis reessayez.";
    private const string LocalWaptAdminCredentialsInvalidMessage = "Le profil WAPT local a bien ete trouve sur ce poste et la cle privee locale a bien ete deverrouillee, mais l'identifiant admin WAPT ou le mot de passe serveur fourni en complement est refuse par l'API WAPT. Verifiez ce compte admin WAPT, son mot de passe et ses autorisations cote serveur.";
    private const string LocalWaptClientCertificateRejectedMessage = "Le profil WAPT local a bien ete trouve sur ce poste et sa cle privee locale a bien ete deverrouillee, mais meme avec le flux WAPT local complet, le serveur WAPT refuse encore le certificat client presente par ce profil. L'application locale est donc correctement configuree pour ce mode ; verifiez maintenant cote serveur que ce certificat est bien autorise, que l'association certificat/utilisateur attendue est correcte et que la confiance serveur attendue pour ce certificat est valide.";

    public static string BuildConfigurationIssueMessage(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return ClassifyIssue(
                BridgeExecutionFailureKind.StartFailed,
                exception.Message,
                exception.Message)
            ?? "La configuration de connexion WAPT n'est pas exploitable. Verifiez les champs obligatoires dans Settings.";
    }

    public static string BuildExecutionIssueMessage(
        BridgeExecutionFailureKind failureKind,
        string? failureMessage,
        string? standardError)
    {
        return ClassifyIssue(failureKind, failureMessage, standardError)
            ?? failureKind switch
            {
                BridgeExecutionFailureKind.Timeout => "Le serveur WAPT a mis trop de temps a repondre. Verifiez la connectivite ou augmentez le timeout.",
                BridgeExecutionFailureKind.NoOutput or BridgeExecutionFailureKind.InvalidJson => "La connexion WAPT a renvoye une reponse non exploitable. Consultez les logs si besoin.",
                BridgeExecutionFailureKind.StartFailed => "La connexion WAPT n'a pas pu demarrer. Verifiez Python ou les options techniques dans Settings.",
                BridgeExecutionFailureKind.ProcessFailed => "La lecture WAPT a echoue avant le chargement de l'inventaire. Consultez les logs si besoin.",
                BridgeExecutionFailureKind.Cancelled => "La lecture WAPT a ete annulee.",
                _ => "La lecture WAPT a echoue avant le chargement de l'inventaire. Consultez les logs si besoin.",
            };
    }

    public static string BuildWarningMessage(int ignoredElementsCount, int anomaliesCount)
    {
        if (ignoredElementsCount > 0 && anomaliesCount > 0)
        {
            return "Certaines donnees lues depuis WAPT etaient incompletes, invalides ou en double. Le cache local a ete mis a jour avec les donnees valides.";
        }

        if (ignoredElementsCount > 0)
        {
            return "Certaines donnees lues depuis WAPT ont ete ignorees pendant la mise a jour locale. Le cache local a ete mis a jour avec les donnees valides.";
        }

        if (anomaliesCount > 0)
        {
            return "Certaines donnees lues depuis WAPT ont ete ajustees pendant la mise a jour locale. Le cache local a ete mis a jour avec les donnees valides.";
        }

        return "La lecture WAPT s'est terminee avec quelques ajustements de donnees avant mise a jour du cache local.";
    }

    public static string? BuildHistoryMessage(
        string status,
        string? storedMessage,
        int ignoredElementsCount,
        int anomaliesCount)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return NormalizeStoredMessage(storedMessage);
        }

        if (status.Equals("Warning", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(storedMessage) || LooksLikeLegacyWarningSummary(storedMessage))
            {
                return BuildWarningMessage(ignoredElementsCount, anomaliesCount);
            }

            return NormalizeStoredMessage(storedMessage);
        }

        if (status.Equals("Error", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(storedMessage))
            {
                return "La cause exacte n'a pas pu etre determinee. Consultez les logs pour le detail technique.";
            }

            return ClassifyIssue(BridgeExecutionFailureKind.UnexpectedError, storedMessage, storedMessage)
                ?? NormalizeStoredMessage(storedMessage);
        }

        if (status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return NormalizeStoredMessage(storedMessage) ?? "La lecture WAPT a ete annulee avant la fin du traitement.";
        }

        return NormalizeStoredMessage(storedMessage);
    }

    private static string? ClassifyIssue(
        BridgeExecutionFailureKind failureKind,
        string? failureMessage,
        string? standardError)
    {
        var classifiedFailure = WaptBridgeFailureClassifier.Classify(failureKind, failureMessage, standardError);
        if (classifiedFailure == WaptBridgeFailureClassification.LocalWaptPrivateKeySecretRequired)
        {
            return "Le profil WAPT local detecte utilise une cle privee chiffree. Saisissez le secret de cette cle pour poursuivre le test de connexion ou la synchronisation.";
        }

        if (classifiedFailure == WaptBridgeFailureClassification.LocalWaptPrivateKeySecretInvalid)
        {
            return "Le secret saisi pour la cle privee du profil WAPT local est incorrect. Reessayez avec le bon secret pour poursuivre le mode WAPT local.";
        }

        if (classifiedFailure == WaptBridgeFailureClassification.LocalWaptAdminCredentialsRequired)
        {
            return LocalWaptAdminCredentialsRequiredMessage;
        }

        if (classifiedFailure == WaptBridgeFailureClassification.LocalWaptAdminCredentialsInvalid)
        {
            return LocalWaptAdminCredentialsInvalidMessage;
        }

        if (classifiedFailure == WaptBridgeFailureClassification.LocalWaptClientCertificateRejected)
        {
            return LocalWaptClientCertificateRejectedMessage;
        }

        if (failureKind == BridgeExecutionFailureKind.Timeout)
        {
            return "Le serveur WAPT a mis trop de temps a repondre. Verifiez la connectivite ou augmentez le timeout.";
        }

        if (failureKind is BridgeExecutionFailureKind.NoOutput or BridgeExecutionFailureKind.InvalidJson)
        {
            return "La connexion WAPT a renvoye une reponse non exploitable. Consultez les logs si besoin.";
        }

        if (failureKind == BridgeExecutionFailureKind.Cancelled)
        {
            return "La lecture WAPT a ete annulee.";
        }

        var lookupText = BuildLookupText(failureMessage, standardError);
        if (string.IsNullOrWhiteSpace(lookupText))
        {
            return null;
        }

        if (ContainsAny(lookupText,
                "repertoire de travail configure pour le bridge est introuvable",
                "working directory"))
        {
            return "Le repertoire de travail configure est introuvable. Verifiez les options techniques dans Settings.";
        }

        if (ContainsAny(lookupText,
                "script python du bridge est introuvable",
                "script bridge est introuvable",
                "can't open file",
                "can not open file"))
        {
            return "Le script bridge est introuvable. Verifiez le chemin du script Python dans Settings.";
        }

        if (ContainsAny(lookupText,
                "binaire python",
                "python requis",
                "python.exe")
            && ContainsAny(lookupText,
                "introuvable",
                "cannot find",
                "could not be started",
                "unable to start"))
        {
            return "Python est introuvable. Verifiez le chemin du binaire Python dans Settings.";
        }

        if (ContainsAny(lookupText,
                "bridge wapt n'est pas configure",
                "bridge n'est pas configure"))
        {
            return "La connexion WAPT n'est pas completement configuree. Verifiez les options techniques dans Settings.";
        }

        if (ContainsAny(lookupText,
                "local wapt configuration file",
                "waptconsole.ini",
                "wapt-get.ini")
            && ContainsAny(lookupText,
                "not found",
                "aucune",
                "expected a usable",
                "no local wapt configuration"))
        {
            return "Aucune configuration WAPT locale exploitable n'a ete detectee. Verifiez WaptStudio ou l'installation WAPT locale sur ce poste, puis reessayez en mode WAPT local.";
        }

        if (ContainsAny(lookupText,
                "local wapt python runtime",
                "common.py")
            && ContainsAny(lookupText,
                "unable to load",
                "introuvable",
                "not available"))
        {
            return "Le runtime Python WAPT local est introuvable ou incomplet. Verifiez l'installation WAPT locale sur ce poste ou le chemin Python configure dans Settings.";
        }

        if (ContainsAny(lookupText,
                "local wapt private key requires a password",
                "private key is encrypted, but no password",
                "non-interactive mode"))
        {
            return "Le profil WAPT local detecte utilise une cle privee chiffree. Saisissez le secret de cette cle pour poursuivre le test de connexion ou la synchronisation.";
        }

        if (ContainsAny(lookupText,
                "local wapt private key secret was rejected",
                "error_code=local_wapt_private_key_secret_invalid"))
        {
            return "Le secret saisi pour la cle privee du profil WAPT local est incorrect. Reessayez avec le bon secret pour poursuivre le mode WAPT local.";
        }

        if (ContainsAny(lookupText,
            "local wapt admin credentials are required",
            "local wapt server api requires additional admin credentials",
            "error_code=local_wapt_admin_credentials_required"))
        {
            return LocalWaptAdminCredentialsRequiredMessage;
        }

        if (ContainsAny(lookupText,
            "local wapt admin credentials were rejected",
            "error_code=local_wapt_admin_credentials_invalid"))
        {
            return LocalWaptAdminCredentialsInvalidMessage;
        }

        if (ContainsAny(lookupText,
                "local wapt client certificate",
                "matching private key",
                "can not be found or decrypted"))
        {
            return "Le certificat client du profil WAPT local n'a pas pu etre rapproche d'une cle privee exploitable. Verifiez la configuration locale WAPT ou basculez temporairement sur le mode certificat client avance.";
        }

        if (ContainsAny(lookupText,
                "local wapt client certificate was refused",
                "error_code=local_wapt_client_certificate_refused"))
        {
            return LocalWaptClientCertificateRejectedMessage;
        }

        if (ContainsAny(lookupText,
                "pkcs#12",
                ".p12",
                ".pfx")
            && ContainsAny(lookupText,
                "no pkcs#12 password was loaded",
                "the pkcs#12 file may require a password"))
        {
            return "Le mot de passe du certificat client PKCS#12 n'a pas ete charge depuis la variable d'environnement attendue. Verifiez la variable utilisee et le parametre --password-env si vous lancez le bridge manuellement.";
        }

        if (ContainsAny(lookupText,
                "pkcs#12",
                ".p12",
                ".pfx")
            && ContainsAny(lookupText,
                "cryptography",
                "python package",
                "python environment"))
        {
            return "Le mode PKCS#12 n'est pas disponible dans l'environnement Python configure. Verifiez que le package cryptography est bien installe pour le Python utilise par WaptInventory.";
        }

        if (ContainsAny(lookupText,
                "pkcs#12",
                ".p12",
                ".pfx")
            && ContainsAny(lookupText,
                "not a valid pkcs#12 container",
                "could not deserialize pkcs12 data"))
        {
            return "Le fichier PKCS#12 est invalide ou illisible. Verifiez que le fichier .p12/.pfx n'est pas corrompu et correspond bien a un conteneur PKCS#12 valide.";
        }

        if (ContainsAny(lookupText,
                "pkcs#12",
                ".p12",
                ".pfx")
            && ContainsAny(lookupText,
                "does not exist",
                "introuvable",
                "not found"))
        {
            return "Le fichier de certificat client PKCS#12 est introuvable. Verifiez le chemin du fichier .p12/.pfx dans Settings.";
        }

        if (ContainsAny(lookupText,
                "pkcs#12",
                ".p12",
                ".pfx")
            && ContainsAny(lookupText,
                "password loaded from",
                "password is incorrect",
                "network password is not correct",
                "invalid password",
                "mot de passe",
                "was rejected"))
        {
            return "Le mot de passe du certificat client PKCS#12 est incorrect. Verifiez le fichier .p12/.pfx et le mot de passe saisi.";
        }

        if (ContainsAny(lookupText,
                "pkcs#12",
                ".p12",
                ".pfx")
            && ContainsAny(lookupText,
                "internal pkcs#12 conversion failed",
                "temporary certificate files",
                "temporary pem"))
        {
            return "Le certificat PKCS#12 a bien ete lu mais sa conversion interne en fichiers temporaires a echoue. Consultez les logs techniques si le probleme persiste.";
        }

        if (ContainsAny(lookupText,
                "pkcs#12",
                ".p12",
                ".pfx")
            && ContainsAny(lookupText,
                "private key",
                "cle privee",
                "unsupported private key algorithm"))
        {
            return "Le fichier PKCS#12 ne contient pas de certificat client exploitable avec sa cle privee. Verifiez le contenu du fichier .p12/.pfx.";
        }

        if (ContainsAny(lookupText,
                "url du serveur wapt",
                "wapt server url"))
        {
            return "L'URL du serveur WAPT est absente ou invalide. Le certificat sert a l'authentification mais ne remplace pas l'adresse du serveur. Verifiez le champ URL dans Settings ou la configuration WAPT locale.";
        }

        if (ContainsAny(lookupText,
                "ssl certificate error",
                "http 400")
            && ContainsAny(lookupText,
                "certificate",
                "certificat",
                "ssl"))
        {
            return "Le serveur WAPT a refuse le certificat client presente. Verifiez que vous utilisez le bon certificat, la cle associee et le mot de passe correspondant.";
        }

        if (ContainsAny(lookupText,
                "certificate",
                "certificat",
                "client certificate",
                "client private key",
                "private key password",
                "pass phrase",
                "bad decrypt",
                "private key",
                "ssl",
                "tls",
                "pem",
                "cafile",
                "cert_chain"))
        {
            return "La connexion SSL ou le certificat a ete refuse. Verifiez le certificat client, la cle privee associee, le mot de passe de cle si elle est chiffree, le certificat CA du serveur et l'option de verification SSL.";
        }

        if (ContainsAny(lookupText,
                "authentication failed",
                "http 401",
                "http 403",
                "refuse l'acces"))
        {
            return "Le serveur WAPT a refuse l'acces. Verifiez l'identifiant de connexion, le mot de passe si necessaire, le certificat client et les droits.";
        }

        if (ContainsAny(lookupText,
                "timed out",
                "timeout",
                "depasse le delai"))
        {
            return "Le serveur WAPT ou le bridge a mis trop de temps a repondre. Verifiez la connectivite ou augmentez le timeout.";
        }

        if (ContainsAny(lookupText,
                "unable to reach the wapt server",
                "network failure while contacting",
                "connection refused",
                "remote name could not be resolved",
                "no such host",
                "name or service not known",
                "forcibly closed",
                "proxy",
                "unreachable"))
        {
            return "Le serveur WAPT est inaccessible. Verifiez l'URL, le reseau et le proxy si necessaire.";
        }

        if (ContainsAny(lookupText,
                "json",
                "stdout",
                "payload",
                "not valid json"))
        {
            return "Le bridge a renvoye une reponse non exploitable. Verifiez le script configure et consultez les logs si besoin.";
        }

        if (failureKind == BridgeExecutionFailureKind.StartFailed)
        {
            return "La connexion WAPT n'a pas pu demarrer. Verifiez Python ou les options techniques dans Settings.";
        }

        if (failureKind == BridgeExecutionFailureKind.ProcessFailed)
        {
            return "La lecture WAPT a echoue avant le chargement de l'inventaire. Consultez les logs si besoin.";
        }

        return null;
    }

    private static bool ContainsAny(string value, params string[] fragments)
    {
        return fragments.Any(fragment => value.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static string? NormalizeStoredMessage(string? value)
    {
        var normalizedValue = ExtractFirstMeaningfulLine(value);
        return string.IsNullOrWhiteSpace(normalizedValue)
            ? null
            : normalizedValue;
    }

    private static bool LooksLikeLegacyWarningSummary(string value)
    {
        return value.Contains("Importes:", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Ignores:", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Anomalies:", StringComparison.OrdinalIgnoreCase)
            || value.Contains("snapshot du bridge", StringComparison.OrdinalIgnoreCase);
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

    private static string? ExtractFirstMeaningfulLine(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        foreach (var line in value
                     .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var normalizedLine = RemoveLogPrefix(line.Trim());

            if (!string.IsNullOrWhiteSpace(normalizedLine))
            {
                return normalizedLine;
            }
        }

        return null;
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
}