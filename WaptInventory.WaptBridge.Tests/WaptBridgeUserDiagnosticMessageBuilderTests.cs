using WaptInventory.Core.Services;
using Xunit;

namespace WaptInventory.WaptBridge.Tests;

public sealed class WaptBridgeUserDiagnosticMessageBuilderTests
{
    [Fact]
    public void BuildExecutionIssueMessage_ReturnsPkcs12PasswordNotLoadedMessage_WhenPasswordWasNotLoadedFromEnvironment()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.StartFailed,
            "No PKCS#12 password was loaded from environment variable WAPT_TEST_PFX_PASSWORD. The PKCS#12 file may require a password.",
            string.Empty);

        Assert.Equal(
            "Le mot de passe du certificat client PKCS#12 n'a pas ete charge depuis la variable d'environnement attendue. Verifiez la variable utilisee et le parametre --password-env si vous lancez le bridge manuellement.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsPkcs12CryptographyMessage_WhenPythonDependencyIsMissing()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.ProcessFailed,
            "PKCS#12 client certificates require the cryptography Python package in the configured Python environment.",
            string.Empty);

        Assert.Equal(
            "Le mode PKCS#12 n'est pas disponible dans l'environnement Python configure. Verifiez que le package cryptography est bien installe pour le Python utilise par WaptInventory.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsMissingPkcs12Message_WhenPkcs12FileIsMissing()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.StartFailed,
            "The PKCS#12 client certificate file does not exist: X:\\certs\\client.p12",
            string.Empty);

        Assert.Equal(
            "Le fichier de certificat client PKCS#12 est introuvable. Verifiez le chemin du fichier .p12/.pfx dans Settings.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsPkcs12PasswordMessage_WhenPasswordIsIncorrect()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.StartFailed,
            "Unable to open the PKCS#12 client certificate because the password loaded from environment variable WAPT_TEST_PFX_PASSWORD was rejected.",
            string.Empty);

        Assert.Equal(
            "Le mot de passe du certificat client PKCS#12 est incorrect. Verifiez le fichier .p12/.pfx et le mot de passe saisi.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsPkcs12InvalidFileMessage_WhenPkcs12ContainerCannotBeDeserialized()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.StartFailed,
            "The PKCS#12 client certificate file is not a valid PKCS#12 container.",
            string.Empty);

        Assert.Equal(
            "Le fichier PKCS#12 est invalide ou illisible. Verifiez que le fichier .p12/.pfx n'est pas corrompu et correspond bien a un conteneur PKCS#12 valide.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsPkcs12InternalConversionMessage_WhenTemporaryPemConversionFails()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.StartFailed,
            "Internal PKCS#12 conversion failed while preparing temporary certificate files: boom",
            string.Empty);

        Assert.Equal(
            "Le certificat PKCS#12 a bien ete lu mais sa conversion interne en fichiers temporaires a echoue. Consultez les logs techniques si le probleme persiste.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsClientCertificateRejectionMessage_WhenServerRespondsWithSslCertificateError()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.ProcessFailed,
            "The external process returned a non-zero exit code (4).",
            "[error] WAPT API request failed for https://wapt.infra.lozere.fr/api/v1/hosts?limit=10000 (HTTP 400). <html>\n<head><title>400 The SSL certificate error</title></head>\n<body><center>The SSL certificate error</center></body></html>");

        Assert.Equal(
            "Le serveur WAPT a refuse le certificat client presente. Verifiez que vous utilisez le bon certificat, la cle associee et le mot de passe correspondant.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsMissingLocalWaptConfigMessage_WhenNoLocalProfileIsDetected()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.StartFailed,
            "No local WAPT configuration file was found. Expected a usable waptconsole.ini or wapt-get.ini profile for automatic local-WAPT mode.",
            string.Empty);

        Assert.Equal(
            "Aucune configuration WAPT locale exploitable n'a ete detectee. Verifiez WaptStudio ou l'installation WAPT locale sur ce poste, puis reessayez en mode WAPT local.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsEncryptedLocalKeyMessage_WhenLocalWaptKeyRequiresInteractivePassword()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.StartFailed,
            "The local WAPT private key secret is required to unlock the detected encrypted private key. error_code=local_wapt_private_key_secret_required",
            string.Empty);

        Assert.Equal(
            "Le profil WAPT local detecte utilise une cle privee chiffree. Saisissez le secret de cette cle pour poursuivre le test de connexion ou la synchronisation.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsInvalidLocalKeySecretMessage_WhenProvidedSecretIsRejected()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.ProcessFailed,
            "The external process returned a non-zero exit code (2).",
            "[error] The local WAPT private key secret was rejected while unlocking the detected encrypted private key. error_code=local_wapt_private_key_secret_invalid");

        Assert.Equal(
            "Le secret saisi pour la cle privee du profil WAPT local est incorrect. Reessayez avec le bon secret pour poursuivre le mode WAPT local.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsAdminCredentialsRequiredMessage_WhenLocalApiNeedsSupplementalAdminCredentials()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.ProcessFailed,
            "The external process returned a non-zero exit code (4).",
            "[error] The local WAPT server API requires additional admin credentials for https://wapt.example.local/api/v1/hosts (HTTP 401). error_code=local_wapt_admin_credentials_required");

        Assert.Equal(
            "Le profil WAPT local a bien ete trouve sur ce poste et la cle privee locale a bien ete deverrouillee, mais l'API du serveur WAPT demande en plus un identifiant admin WAPT et son mot de passe. Renseignez ces identifiants dans le mode WAPT local puis reessayez.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsAdminCredentialsInvalidMessage_WhenSupplementalAdminCredentialsAreRejected()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.ProcessFailed,
            "The external process returned a non-zero exit code (4).",
            "[error] The local WAPT admin credentials were rejected by the server for https://wapt.example.local/api/v1/hosts (HTTP 401). error_code=local_wapt_admin_credentials_invalid");

        Assert.Equal(
            "Le profil WAPT local a bien ete trouve sur ce poste et la cle privee locale a bien ete deverrouillee, mais l'identifiant admin WAPT ou le mot de passe serveur fourni en complement est refuse par l'API WAPT. Verifiez ce compte admin WAPT, son mot de passe et ses autorisations cote serveur.",
            message);
    }

    [Fact]
    public void BuildExecutionIssueMessage_ReturnsLocalCertificateRejectedMessage_WhenServerRefusesLocalProfile()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            BridgeExecutionFailureKind.ProcessFailed,
            "The external process returned a non-zero exit code (4).",
            "[error] The local WAPT client certificate was refused by the server at https://wapt.example.local/api/v1/hosts (HTTP 400). error_code=local_wapt_client_certificate_refused <html><title>400 The SSL certificate error</title></html>");

        Assert.Equal(
            "Le profil WAPT local a bien ete trouve sur ce poste et sa cle privee locale a bien ete deverrouillee, mais meme avec le flux WAPT local complet, le serveur WAPT refuse encore le certificat client presente par ce profil. L'application locale est donc correctement configuree pour ce mode ; verifiez maintenant cote serveur que ce certificat est bien autorise, que l'association certificat/utilisateur attendue est correcte et que la confiance serveur attendue pour ce certificat est valide.",
            message);
    }

    [Fact]
    public void BuildHistoryMessage_ReturnsLocalCertificateRejectedMessage_WhenStoredErrorContainsKnownLocalRefusalCode()
    {
        var message = WaptBridgeUserDiagnosticMessageBuilder.BuildHistoryMessage(
            "Error",
            "[error] The local WAPT client certificate was refused by the server at https://wapt.example.local/api/v1/hosts (HTTP 400). error_code=local_wapt_client_certificate_refused <html><title>400 The SSL certificate error</title></html>",
            0,
            0);

        Assert.Equal(
            "Le profil WAPT local a bien ete trouve sur ce poste et sa cle privee locale a bien ete deverrouillee, mais meme avec le flux WAPT local complet, le serveur WAPT refuse encore le certificat client presente par ce profil. L'application locale est donc correctement configuree pour ce mode ; verifiez maintenant cote serveur que ce certificat est bien autorise, que l'association certificat/utilisateur attendue est correcte et que la confiance serveur attendue pour ce certificat est valide.",
            message);
    }
}