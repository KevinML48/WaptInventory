using WaptInventory.Core.Settings;
using Xunit;

namespace WaptInventory.Infrastructure.Tests;

public sealed class WaptInstalledConfigurationResolverTests : IDisposable
{
    private readonly string _temporaryDirectoryPath;

    public WaptInstalledConfigurationResolverTests()
    {
        _temporaryDirectoryPath = Path.Combine(Path.GetTempPath(), "waptinventory-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_temporaryDirectoryPath);
    }

    [Fact]
    public void ResolveServerUrl_ReturnsExplicitValue_WhenProvided()
    {
        var resolvedServerUrl = WaptInstalledConfigurationResolver.ResolveServerUrl(
            "https://configured.example.local",
            Enumerable.Empty<string>());

        Assert.Equal("https://configured.example.local", resolvedServerUrl);
    }

    [Fact]
    public void ResolveServerUrl_ReadsInstalledConfiguration_WhenExplicitValueIsMissing()
    {
        var iniFilePath = Path.Combine(_temporaryDirectoryPath, "wapt-get.ini");
        File.WriteAllText(
            iniFilePath,
            "[global]\nrepo_url=https://repo.example.local/wapt\nwapt_server=https://wapt.example.local\n");

        var resolvedServerUrl = WaptInstalledConfigurationResolver.ResolveServerUrl(
            null,
            new[] { iniFilePath });

        Assert.Equal("https://wapt.example.local", resolvedServerUrl);
    }

    [Fact]
    public void ResolveEffectiveSettings_ReadsTlsSettingsFromInstalledConfiguration()
    {
        var iniFilePath = Path.Combine(_temporaryDirectoryPath, "wapt-get.ini");
        var personalCertificatePath = Path.Combine(_temporaryDirectoryPath, "agent.p12");
        var personalCertificateCrtPath = Path.Combine(_temporaryDirectoryPath, "agent.crt");
        var personalCertificatePemPath = Path.Combine(_temporaryDirectoryPath, "agent.pem");
        var serverCaCertificatePath = Path.Combine(_temporaryDirectoryPath, "server-ca.crt");

        File.WriteAllText(personalCertificatePath, "placeholder");
        File.WriteAllText(personalCertificateCrtPath, "certificate");
        File.WriteAllText(personalCertificatePemPath, "private-key");
        File.WriteAllText(serverCaCertificatePath, "server-ca");
        File.WriteAllText(
            iniFilePath,
            $"[global]\nwapt_server=https://wapt.example.local\nverify_cert={serverCaCertificatePath}\npersonal_certificate_path={personalCertificatePath}\npersonal_certificate_password=top-secret\n");

        var resolvedSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(
            new WaptApplicationSettings
            {
                AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
                ConnectionProfileName = "Equipe pilote",
            },
            new[] { iniFilePath });

        Assert.Equal("https://wapt.example.local", resolvedSettings.WaptServerUrl);
        Assert.Equal(serverCaCertificatePath, resolvedSettings.ServerCertificateAuthorityPath);
        Assert.Equal(personalCertificatePath, resolvedSettings.ClientPkcs12Path);
        Assert.Null(resolvedSettings.ClientCertificatePath);
        Assert.Null(resolvedSettings.ClientPrivateKeyPath);
        Assert.Equal("Equipe pilote", resolvedSettings.ConnectionProfileName);
        Assert.Null(resolvedSettings.UserName);
        Assert.Null(resolvedSettings.ConnectionPassword);
        Assert.Equal(
            "top-secret",
            WaptInstalledConfigurationResolver.ResolveClientPkcs12Password(
                resolvedSettings,
                new[] { iniFilePath }));
        Assert.Null(WaptInstalledConfigurationResolver.ResolveClientPrivateKeyPassword(
            resolvedSettings,
            new[] { iniFilePath }));
    }

    [Fact]
    public void ResolveEffectiveSettings_PrefersUserLocalConsoleProfile_WhenItIsProvidedBeforeInstalledAgentConfig()
    {
        var consoleIniFilePath = Path.Combine(_temporaryDirectoryPath, "waptconsole.ini");
        var agentIniFilePath = Path.Combine(_temporaryDirectoryPath, "wapt-get.ini");
        var consoleCertificatePath = Path.Combine(_temporaryDirectoryPath, "console.crt");
        var consolePrivateKeyPath = Path.Combine(_temporaryDirectoryPath, "console.pem");
        var agentCertificatePath = Path.Combine(_temporaryDirectoryPath, "agent.p12");

        File.WriteAllText(consoleCertificatePath, "console-certificate");
        File.WriteAllText(consolePrivateKeyPath, "console-private-key");
        File.WriteAllText(agentCertificatePath, "agent-bundle");
        File.WriteAllText(
            consoleIniFilePath,
            $"[global]\nwapt_server=https://console.example.local\npersonal_certificate_path={consoleCertificatePath}\n");
        File.WriteAllText(
            agentIniFilePath,
            $"[global]\nwapt_server=https://agent.example.local\npersonal_certificate_path={agentCertificatePath}\npersonal_certificate_password=agent-secret\n");

        var resolvedSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(
            new WaptApplicationSettings
            {
                AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
            },
            new[] { consoleIniFilePath, agentIniFilePath });

        Assert.Equal("https://console.example.local", resolvedSettings.WaptServerUrl);
        Assert.Equal(consoleCertificatePath, resolvedSettings.ClientCertificatePath);
        Assert.Equal(consolePrivateKeyPath, resolvedSettings.ClientPrivateKeyPath);
        Assert.Null(resolvedSettings.ClientPkcs12Path);
    }

    [Fact]
    public void ResolveEffectiveSettings_DoesNotReinjectInstalledClientCertificate_WhenUserNamePasswordModeIsSelected()
    {
        var iniFilePath = Path.Combine(_temporaryDirectoryPath, "wapt-get.ini");
        var installedCertificateBundlePath = Path.Combine(_temporaryDirectoryPath, "agent.p12");

        File.WriteAllText(installedCertificateBundlePath, "bundle");
        File.WriteAllText(
            iniFilePath,
            $"[global]\npersonal_certificate_path={installedCertificateBundlePath}\npersonal_certificate_password=top-secret\n");

        var resolvedSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(
            new WaptApplicationSettings
            {
                AuthenticationMode = WaptAuthenticationMode.UserNamePassword,
                WaptServerUrl = "https://manual.example.local",
                UserName = "svc-wapt",
                ConnectionPassword = "manual-secret",
            },
            new[] { iniFilePath });

        Assert.Equal("https://manual.example.local", resolvedSettings.WaptServerUrl);
        Assert.Equal("svc-wapt", resolvedSettings.UserName);
        Assert.Equal("manual-secret", resolvedSettings.ConnectionPassword);
        Assert.Null(resolvedSettings.ClientPkcs12Path);
        Assert.Null(resolvedSettings.ClientCertificatePath);
        Assert.Null(resolvedSettings.ClientPrivateKeyPath);
        Assert.Null(WaptInstalledConfigurationResolver.ResolveClientPkcs12Password(
            resolvedSettings,
            new[] { iniFilePath }));
    }

    [Fact]
    public void ResolveEffectiveSettings_PreservesExplicitPemConfiguration_WhenItIsComplete()
    {
        var iniFilePath = Path.Combine(_temporaryDirectoryPath, "wapt-get.ini");
        var installedCertificateBundlePath = Path.Combine(_temporaryDirectoryPath, "agent.p12");
        var explicitCertificatePath = Path.Combine(_temporaryDirectoryPath, "manual.crt");
        var explicitPrivateKeyPath = Path.Combine(_temporaryDirectoryPath, "manual.pem");

        File.WriteAllText(installedCertificateBundlePath, "bundle");
        File.WriteAllText(explicitCertificatePath, "manual-certificate");
        File.WriteAllText(explicitPrivateKeyPath, "manual-private-key");
        File.WriteAllText(
            iniFilePath,
            $"[global]\npersonal_certificate_path={installedCertificateBundlePath}\npersonal_certificate_password=top-secret\n");

        var resolvedSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(
            new WaptApplicationSettings
            {
                AuthenticationMode = WaptAuthenticationMode.ClientCertificate,
                ClientCertificatePath = explicitCertificatePath,
                ClientPrivateKeyPath = explicitPrivateKeyPath,
            },
            new[] { iniFilePath });

        Assert.Null(resolvedSettings.ClientPkcs12Path);
        Assert.Equal(explicitCertificatePath, resolvedSettings.ClientCertificatePath);
        Assert.Equal(explicitPrivateKeyPath, resolvedSettings.ClientPrivateKeyPath);
    }

    [Fact]
    public void ResolveServerUrl_ReturnsNull_WhenInstalledConfigurationDoesNotExposeServerUrl()
    {
        var iniFilePath = Path.Combine(_temporaryDirectoryPath, "wapt-get.ini");
        File.WriteAllText(
            iniFilePath,
            "[global]\nrepo_url=https://repo.example.local/wapt\n");

        var resolvedServerUrl = WaptInstalledConfigurationResolver.ResolveServerUrl(
            null,
            new[] { iniFilePath });

        Assert.Null(resolvedServerUrl);
    }

    [Fact]
    public void PrepareForPersistence_PreservesSupplementalAdminCredentials_WhenAutomaticModeIsSelected()
    {
        var persistedSettings = WaptInstalledConfigurationResolver.PrepareForPersistence(
            new WaptApplicationSettings
            {
                AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
                WaptServerUrl = "https://manual.example.local",
                UserName = "svc-wapt",
                ConnectionPassword = "manual-secret",
                ClientPkcs12Path = @"C:\certs\client.p12",
                ClientPkcs12Password = "p12-secret",
                ServerCertificateAuthorityPath = @"C:\certs\ca.crt",
            });

        Assert.Equal(WaptAuthenticationMode.AutomaticFromLocalWapt, persistedSettings.AuthenticationMode);
        Assert.Null(persistedSettings.WaptServerUrl);
        Assert.Equal("svc-wapt", persistedSettings.UserName);
        Assert.Equal("manual-secret", persistedSettings.ConnectionPassword);
        Assert.Null(persistedSettings.ClientPkcs12Path);
        Assert.Null(persistedSettings.ClientPkcs12Password);
        Assert.Null(persistedSettings.ServerCertificateAuthorityPath);
    }

    [Fact]
    public void ResolveEffectiveSettings_PreservesSupplementalAdminCredentials_WhenAutomaticModeIsSelected()
    {
        var iniFilePath = Path.Combine(_temporaryDirectoryPath, "wapt-get.ini");
        var personalCertificatePath = Path.Combine(_temporaryDirectoryPath, "agent.crt");
        var personalCertificatePrivateKeyPath = Path.Combine(_temporaryDirectoryPath, "agent.pem");

        File.WriteAllText(personalCertificatePath, "certificate");
        File.WriteAllText(personalCertificatePrivateKeyPath, "private-key");
        File.WriteAllText(
            iniFilePath,
            $"[global]\nwapt_server=https://wapt.example.local\npersonal_certificate_path={personalCertificatePath}\n");

        var resolvedSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(
            new WaptApplicationSettings
            {
                AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
                UserName = "admin-wapt",
                ConnectionPassword = "admin-secret",
            },
            new[] { iniFilePath });

        Assert.Equal("https://wapt.example.local", resolvedSettings.WaptServerUrl);
        Assert.Equal("admin-wapt", resolvedSettings.UserName);
        Assert.Equal("admin-secret", resolvedSettings.ConnectionPassword);
        Assert.Equal(personalCertificatePath, resolvedSettings.ClientCertificatePath);
        Assert.Equal(personalCertificatePrivateKeyPath, resolvedSettings.ClientPrivateKeyPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_temporaryDirectoryPath))
        {
            Directory.Delete(_temporaryDirectoryPath, recursive: true);
        }
    }
}