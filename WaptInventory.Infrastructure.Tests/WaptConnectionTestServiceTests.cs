using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Infrastructure.Services;
using Xunit;

namespace WaptInventory.Infrastructure.Tests;

[Collection(EnvironmentVariableTestCollection.Name)]
public sealed class WaptConnectionTestServiceTests
{
    [Fact]
    public async Task TestConnectionAsync_ReturnsSuccess_AndAddsConfigurationTestFlag()
    {
        using var tempDirectory = new TempDirectory();
        var runner = new CapturingBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            new WaptInventorySnapshot
            {
                ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Machines = [new WaptMachineSnapshot { Hostname = "PC-01", Packages = [] }],
            },
            "{}",
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(15)));
        var service = new WaptConnectionTestService(new WaptBridgeExecutionService(runner, new StubLocalWaptPrivateKeySecretProvider()));

        var result = await service.TestConnectionAsync(CreateValidSettings(tempDirectory));

        Assert.True(result.IsSuccess);
        Assert.Contains("Connexion valide", result.UserMessage);
        Assert.NotNull(runner.LastRequest);
        Assert.Contains("--configuration-test", runner.LastRequest!.Arguments);
    }

    [Fact]
    public async Task TestConnectionAsync_DoesNotInjectInstalledCertificate_WhenUserNamePasswordModeIsSelected()
    {
        using var tempDirectory = new TempDirectory();
        var iniFilePath = Path.Combine(tempDirectory.Path, "wapt-get.ini");
        var installedCertificatePath = Path.Combine(tempDirectory.Path, "agent.p12");

        File.WriteAllText(installedCertificatePath, string.Empty);
        File.WriteAllText(
            iniFilePath,
            $"[global]\npersonal_certificate_path={installedCertificatePath}\npersonal_certificate_password=top-secret\n");

        var originalConfigPath = Environment.GetEnvironmentVariable("WAPTINVENTORY_WAPT_CONFIG_PATH");
        Environment.SetEnvironmentVariable("WAPTINVENTORY_WAPT_CONFIG_PATH", iniFilePath);

        try
        {
            var runner = new CapturingBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
                new WaptInventorySnapshot
                {
                    ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                    GeneratedAtUtc = DateTimeOffset.UtcNow,
                    Machines = [],
                },
                "{}",
                string.Empty,
                0,
                TimeSpan.FromMilliseconds(5)));
            var service = new WaptConnectionTestService(new WaptBridgeExecutionService(runner, new StubLocalWaptPrivateKeySecretProvider()));

            var result = await service.TestConnectionAsync(CreateValidSettings(tempDirectory));

            Assert.True(result.IsSuccess);
            Assert.NotNull(runner.LastRequest);
            Assert.DoesNotContain(WaptBridgeEnvironmentVariables.ClientPkcs12Path, runner.LastRequest!.EnvironmentVariables.Keys);
            Assert.DoesNotContain(WaptBridgeEnvironmentVariables.ClientCertificatePath, runner.LastRequest.EnvironmentVariables.Keys);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WAPTINVENTORY_WAPT_CONFIG_PATH", originalConfigPath);
        }
    }

    [Fact]
    public async Task TestConnectionAsync_ReturnsClearMessage_WhenServerUrlIsInvalid()
    {
        using var tempDirectory = new TempDirectory();
        var service = new WaptConnectionTestService(new WaptBridgeExecutionService(new CapturingBridgeRunner(_ => throw new InvalidOperationException("Le bridge ne doit pas etre appele.")), new StubLocalWaptPrivateKeySecretProvider()));
        var validSettings = CreateValidSettings(tempDirectory);
        var settings = new WaptApplicationSettings
        {
            AuthenticationMode = validSettings.AuthenticationMode,
            BridgeScriptPath = validSettings.BridgeScriptPath,
            PythonExecutablePath = validSettings.PythonExecutablePath,
            WaptServerUrl = "wapt.example.local",
            UserName = validSettings.UserName,
            ConnectionPassword = validSettings.ConnectionPassword,
            TimeoutSeconds = validSettings.TimeoutSeconds,
            VerifySsl = validSettings.VerifySsl,
        };

        var result = await service.TestConnectionAsync(settings);

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeExecutionFailureKind.StartFailed, result.FailureKind);
        Assert.Contains("URL du serveur WAPT", result.UserMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TestConnectionAsync_RepairsStaleStoredBridgeScriptPath_WithPortableDefault()
    {
        using var tempDirectory = new TempDirectory();
        var runner = new CapturingBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            new WaptInventorySnapshot
            {
                ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Machines = [],
            },
            "{}",
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(15)));
        var service = new WaptConnectionTestService(new WaptBridgeExecutionService(runner, new StubLocalWaptPrivateKeySecretProvider()));
        var validSettings = CreateValidSettings(tempDirectory);
        var defaultBridgeScriptPath = WaptInstalledConfigurationResolver.ResolveDefaultBridgeScriptPath();

        Assert.False(string.IsNullOrWhiteSpace(defaultBridgeScriptPath));

        var settings = new WaptApplicationSettings
        {
            AuthenticationMode = validSettings.AuthenticationMode,
            BridgeScriptPath = Path.Combine(tempDirectory.Path, "stale-profile-bridge.py"),
            PythonExecutablePath = validSettings.PythonExecutablePath,
            WaptServerUrl = validSettings.WaptServerUrl,
            UserName = validSettings.UserName,
            ConnectionPassword = validSettings.ConnectionPassword,
            TimeoutSeconds = validSettings.TimeoutSeconds,
            VerifySsl = validSettings.VerifySsl,
        };

        var result = await service.TestConnectionAsync(settings);

        Assert.True(result.IsSuccess);
        Assert.NotNull(runner.LastRequest);
        Assert.Equal(defaultBridgeScriptPath, runner.LastRequest!.Arguments[0]);
        Assert.Equal(Path.GetDirectoryName(defaultBridgeScriptPath), runner.LastRequest.WorkingDirectory);
    }

    [Fact]
    public async Task TestConnectionAsync_ReturnsClearMessage_WhenAccessIsRefused()
    {
        using var tempDirectory = new TempDirectory();
        var runner = new CapturingBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Failure(
            BridgeExecutionFailureKind.ProcessFailed,
            "HTTP 401 Unauthorized",
            string.Empty,
            "HTTP 401 Unauthorized",
            1,
            TimeSpan.FromMilliseconds(20)));
        var service = new WaptConnectionTestService(new WaptBridgeExecutionService(runner, new StubLocalWaptPrivateKeySecretProvider()));

        var result = await service.TestConnectionAsync(CreateValidSettings(tempDirectory));

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeExecutionFailureKind.ProcessFailed, result.FailureKind);
        Assert.Contains("refuse l'acces", result.UserMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TestConnectionAsync_UsesResolvedAutomaticLocalSettings_WhenPersistedAutomaticSettingsDoNotStoreServerUrl()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var runner = new CapturingBridgeRunner(_ => BridgeExecutionResult<WaptInventorySnapshot>.Success(
            new WaptInventorySnapshot
            {
                ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Machines = [new WaptMachineSnapshot { Hostname = "PC-LOCAL-01", Packages = [] }],
            },
            "{}",
            string.Empty,
            0,
            TimeSpan.FromMilliseconds(15)));
        var service = new WaptConnectionTestService(new WaptBridgeExecutionService(runner, new StubLocalWaptPrivateKeySecretProvider()));

        var result = await service.TestConnectionAsync(CreateAutomaticLocalModeSettings(tempDirectory));

        Assert.True(result.IsSuccess);
        Assert.NotNull(runner.LastRequest);
        Assert.Equal(
            WaptAuthenticationMode.AutomaticFromLocalWapt.ToString(),
            runner.LastRequest!.EnvironmentVariables[WaptBridgeEnvironmentVariables.AuthenticationMode]);
        Assert.Equal(
            "admin-wapt",
            runner.LastRequest.EnvironmentVariables[WaptBridgeEnvironmentVariables.UserName]);
        Assert.Equal(
            "admin-secret",
            runner.LastRequest.EnvironmentVariables["WAPT_PASSWORD"]);
        Assert.Equal(
            Path.Combine(tempDirectory.Path, "waptconsole.ini"),
            runner.LastRequest.EnvironmentVariables[WaptBridgeEnvironmentVariables.ConfigPath]);
        Assert.Equal(
            Path.Combine(tempDirectory.Path, "fake-runtime"),
            runner.LastRequest.EnvironmentVariables[WaptBridgeEnvironmentVariables.RuntimeDirectory]);
    }

    private static WaptApplicationSettings CreateValidSettings(TempDirectory tempDirectory)
    {
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);

        return new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.UserNamePassword,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
            WaptServerUrl = "https://wapt.example.local/",
            UserName = "svc-wapt",
            ConnectionPassword = "top-secret",
            TimeoutSeconds = 90,
            VerifySsl = true,
        };
    }

    private static WaptApplicationSettings CreateAutomaticLocalModeSettings(TempDirectory tempDirectory)
    {
        var pythonExecutableName = OperatingSystem.IsWindows() ? "python.exe" : "python";
        var pythonExecutablePath = Path.Combine(tempDirectory.Path, pythonExecutableName);
        var scriptPath = Path.Combine(tempDirectory.Path, "wapt_inventory_bridge.py");

        File.WriteAllText(pythonExecutablePath, string.Empty);
        File.WriteAllText(scriptPath, string.Empty);

        return new WaptApplicationSettings
        {
            AuthenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt,
            BridgeScriptPath = scriptPath,
            PythonExecutablePath = pythonExecutablePath,
            UserName = "admin-wapt",
            ConnectionPassword = "admin-secret",
            TimeoutSeconds = 90,
            VerifySsl = true,
        };
    }

    private static EnvironmentVariableScope CreateAutomaticLocalModeEnvironment(TempDirectory tempDirectory)
    {
        var runtimeDirectory = Path.Combine(tempDirectory.Path, "fake-runtime");
        var configPath = Path.Combine(tempDirectory.Path, "waptconsole.ini");
        var certificatePath = Path.Combine(tempDirectory.Path, "agent.crt");
        var privateKeyPath = Path.Combine(tempDirectory.Path, "agent.pem");
        var serverCaPath = Path.Combine(tempDirectory.Path, "server-ca.crt");
        var runtimePythonPath = Path.Combine(runtimeDirectory, "python.exe");

        Directory.CreateDirectory(runtimeDirectory);
        File.WriteAllText(Path.Combine(runtimeDirectory, "common.py"), "# fake runtime\n");
        File.WriteAllText(runtimePythonPath, string.Empty);
        File.WriteAllText(certificatePath, "certificate");
        File.WriteAllText(privateKeyPath, "private-key");
        File.WriteAllText(serverCaPath, "server-ca");
        File.WriteAllText(
            configPath,
            $"[global]\nwapt_server=https://wapt.example.local\nverify_cert={serverCaPath}\npersonal_certificate_path={certificatePath}\n");

        return new EnvironmentVariableScope(new Dictionary<string, string?>
        {
            [WaptBridgeEnvironmentVariables.ConfigPath] = configPath,
            [WaptBridgeEnvironmentVariables.RuntimeDirectory] = runtimeDirectory,
        });
    }

    private sealed class CapturingBridgeRunner : IBridgeRunner
    {
        private readonly Func<BridgeExecutionRequest, BridgeExecutionResult<WaptInventorySnapshot>> _resultFactory;

        public CapturingBridgeRunner(Func<BridgeExecutionRequest, BridgeExecutionResult<WaptInventorySnapshot>> resultFactory)
        {
            _resultFactory = resultFactory;
        }

        public BridgeExecutionRequest? LastRequest { get; private set; }

        public Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(BridgeExecutionRequest request, CancellationToken cancellationToken = default)
        {
            if (typeof(TResponse) != typeof(WaptInventorySnapshot))
            {
                throw new InvalidOperationException($"Unexpected bridge payload type: {typeof(TResponse).FullName}");
            }

            LastRequest = request;
            return Task.FromResult((BridgeExecutionResult<TResponse>)(object)_resultFactory(request));
        }
    }

    private sealed class StubLocalWaptPrivateKeySecretProvider : ILocalWaptPrivateKeySecretProvider
    {
        public string? GetCurrentSecret()
        {
            return null;
        }

        public void ForgetCurrentSecret()
        {
        }

        public Task<LocalWaptPrivateKeySecretPromptResult> PromptAsync(
            LocalWaptPrivateKeySecretPromptRequest request,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(LocalWaptPrivateKeySecretPromptResult.Cancelled());
        }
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