namespace WaptInventory.Core.Settings;

public sealed class WaptApplicationSettings
{
    public WaptAuthenticationMode AuthenticationMode { get; init; }

    public string? BridgeExecutablePath { get; init; }

    public string? BridgeScriptPath { get; init; }

    public string? PythonExecutablePath { get; init; }

    public string? ClientPkcs12Path { get; init; }

    public string? ClientPkcs12Password { get; init; }

    public string? ClientCertificatePath { get; init; }

    public string? ClientPrivateKeyPath { get; init; }

    public string? ServerCertificateAuthorityPath { get; init; }

    public bool VerifySsl { get; init; } = true;

    public string? WaptServerUrl { get; init; }

    public string? ConnectionProfileName { get; init; }

    public string? UserName { get; init; }

    public string? ConnectionPassword { get; init; }

    public string? BridgeArguments { get; init; }

    public string? WorkingDirectory { get; init; }

    public int TimeoutSeconds { get; init; } = 90;
}