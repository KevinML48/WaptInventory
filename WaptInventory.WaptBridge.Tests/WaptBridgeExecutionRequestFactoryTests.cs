using WaptInventory.Core.Settings;
using Xunit;

namespace WaptInventory.WaptBridge.Tests;

public sealed class WaptBridgeExecutionRequestFactoryTests
{
    [Fact]
    public void CreateExecutionRequest_IncludesOnlyUserPasswordEnvironmentVariables_WhenUserNamePasswordModeIsConfigured()
    {
        using var tempDirectory = new TempDirectory();
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");
        var serverCaCertificatePath = Path.Combine(tempDirectory.Path, "server-ca.crt");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);
        File.WriteAllText(serverCaCertificatePath, string.Empty);

        var settings = new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.UserNamePassword,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
            ServerCertificateAuthorityPath = serverCaCertificatePath,
            VerifySsl = false,
            WaptServerUrl = "https://wapt.example.local/",
            UserName = "svc-wapt",
            ConnectionPassword = "top-secret",
            TimeoutSeconds = 120,
            BridgeArguments = "--password-env WAPT_PASSWORD",
        };

        var request = WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings);

        Assert.Equal(pythonExecutablePath, request.ExecutablePath);
        Assert.Equal(scriptPath, request.Arguments[0]);
        Assert.Contains("--password-env", request.Arguments);
        Assert.Equal("https://wapt.example.local/", request.EnvironmentVariables["WAPTINVENTORY_WAPT_SERVER_URL"]);
        Assert.Equal("svc-wapt", request.EnvironmentVariables["WAPTINVENTORY_WAPT_USERNAME"]);
        Assert.Equal(serverCaCertificatePath, request.EnvironmentVariables["WAPTINVENTORY_WAPT_CA_CERT"]);
        Assert.Equal("false", request.EnvironmentVariables["WAPTINVENTORY_WAPT_VERIFY_SSL"]);
        Assert.Equal("120", request.EnvironmentVariables["WAPTINVENTORY_WAPT_TIMEOUT_SECONDS"]);
        Assert.Equal("top-secret", request.EnvironmentVariables["WAPT_PASSWORD"]);
        Assert.DoesNotContain(WaptBridgeEnvironmentVariables.ClientPkcs12Path, request.EnvironmentVariables.Keys);
        Assert.DoesNotContain(WaptBridgeEnvironmentVariables.ClientCertificatePath, request.EnvironmentVariables.Keys);
        Assert.DoesNotContain(WaptBridgeEnvironmentVariables.ClientPrivateKeyPath, request.EnvironmentVariables.Keys);
    }

    [Fact]
    public void CreateExecutionRequest_UsesCustomPasswordEnvironmentVariable_WhenRequestedByBridgeArguments()
    {
        using var tempDirectory = new TempDirectory();
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);

        var settings = new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.UserNamePassword,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
            WaptServerUrl = "https://wapt.example.local/",
            UserName = "svc-wapt",
            ConnectionPassword = "profile-secret",
            BridgeArguments = "--password-env CUSTOM_WAPT_PASSWORD",
        };

        var request = WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings);

        Assert.Equal("profile-secret", request.EnvironmentVariables["CUSTOM_WAPT_PASSWORD"]);
        Assert.DoesNotContain("WAPT_PASSWORD", request.EnvironmentVariables.Keys);
    }

    [Fact]
    public void CreateExecutionRequest_IncludesPkcs12EnvironmentVariables_WhenConfigured()
    {
        using var tempDirectory = new TempDirectory();
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");
        var clientPkcs12Path = Path.Combine(tempDirectory.Path, "client.p12");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);
        File.WriteAllText(clientPkcs12Path, string.Empty);

        var settings = new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.ClientCertificate,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
            ClientPkcs12Path = clientPkcs12Path,
            ClientPkcs12Password = "p12-secret",
            WaptServerUrl = "https://wapt.example.local/",
            UserName = "ignored-user",
            ConnectionPassword = "ignored-password",
        };

        var request = WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings);

        Assert.Equal(clientPkcs12Path, request.EnvironmentVariables[WaptBridgeEnvironmentVariables.ClientPkcs12Path]);
        Assert.Equal("p12-secret", request.EnvironmentVariables[WaptBridgeEnvironmentVariables.ClientPkcs12Password]);
        Assert.DoesNotContain(WaptBridgeEnvironmentVariables.UserName, request.EnvironmentVariables.Keys);
        Assert.DoesNotContain("WAPT_PASSWORD", request.EnvironmentVariables.Keys);
    }

    [Fact]
    public void CreateExecutionRequest_IncludesLocalPrivateKeySecret_WhenAutomaticLocalModeUsesTransientSecret()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);

        var settings = new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
        };

        var request = WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings, "local-secret");

        Assert.Equal("local-secret", request.EnvironmentVariables[WaptBridgeEnvironmentVariables.LocalPrivateKeySecret]);
        Assert.Contains(WaptBridgeEnvironmentVariables.ConfigPath, request.EnvironmentVariables.Keys);
        Assert.Contains(WaptBridgeEnvironmentVariables.RuntimeDirectory, request.EnvironmentVariables.Keys);
    }

    [Fact]
    public void CreateExecutionRequest_IncludesSupplementalAdminCredentials_WhenAutomaticLocalModeProvidesThem()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);

        var settings = new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
            UserName = "admin-wapt",
            ConnectionPassword = "admin-secret",
            BridgeArguments = "--password-env CUSTOM_WAPT_PASSWORD",
        };

        var request = WaptBridgeExecutionRequestFactory.CreateExecutionRequest(settings, "local-secret");

        Assert.Equal("admin-wapt", request.EnvironmentVariables[WaptBridgeEnvironmentVariables.UserName]);
        Assert.Equal("admin-secret", request.EnvironmentVariables["CUSTOM_WAPT_PASSWORD"]);
    }

    [Fact]
    public void ParseBridgeArguments_SupportsQuotesAndSeparators()
    {
        var arguments = WaptBridgeExecutionRequestFactory.ParseBridgeArguments("--password-env WAPT_PASSWORD; --label \"Pilot Team\"");

        Assert.Equal(["--password-env", "WAPT_PASSWORD", "--label", "Pilot Team"], arguments);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WaptInventory.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, true);
                }
            }
            catch
            {
            }
        }
    }

    private static EnvironmentVariableScope CreateAutomaticLocalModeEnvironment(TempDirectory tempDirectory)
    {
        var runtimeDirectory = Path.Combine(tempDirectory.Path, "fake-runtime");
        var configPath = Path.Combine(tempDirectory.Path, "waptconsole.ini");
        Directory.CreateDirectory(runtimeDirectory);
        File.WriteAllText(Path.Combine(runtimeDirectory, "common.py"), "# fake runtime\n");
        File.WriteAllText(configPath, "[global]\nwapt_server=https://wapt.example.local\n");

        return new EnvironmentVariableScope(new Dictionary<string, string?>
        {
            [WaptBridgeEnvironmentVariables.RuntimeDirectory] = runtimeDirectory,
            [WaptBridgeEnvironmentVariables.ConfigPath] = configPath,
        });
    }

    private sealed class EnvironmentVariableScope : IDisposable
    {
        private readonly Dictionary<string, string?> _originalValues;

        public EnvironmentVariableScope(IReadOnlyDictionary<string, string?> variables)
        {
            _originalValues = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

            foreach (var variable in variables)
            {
                _originalValues[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
            }
        }

        public void Dispose()
        {
            foreach (var originalValue in _originalValues)
            {
                Environment.SetEnvironmentVariable(originalValue.Key, originalValue.Value);
            }
        }
    }
}