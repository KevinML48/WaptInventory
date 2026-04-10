using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Infrastructure.Services;
using Xunit;

namespace WaptInventory.Infrastructure.Tests;

[Collection(EnvironmentVariableTestCollection.Name)]
public sealed class WaptBridgeExecutionServiceTests
{
    [Fact]
    public async Task RunJsonAsync_RetriesAutomaticLocalMode_WhenLocalSecretIsRequired()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var runner = new SequencedBridgeRunner(
            BridgeExecutionResult<WaptInventorySnapshot>.Failure(
                BridgeExecutionFailureKind.ProcessFailed,
                "The external process returned a non-zero exit code (2).",
                string.Empty,
                "[error] The local WAPT private key secret is required to unlock the detected encrypted private key. error_code=local_wapt_private_key_secret_required",
                2,
                TimeSpan.FromMilliseconds(10)),
            BridgeExecutionResult<WaptInventorySnapshot>.Success(
                CreateSnapshot(),
                "{}",
                string.Empty,
                0,
                TimeSpan.FromMilliseconds(5)));
        var promptProvider = new StubLocalWaptPrivateKeySecretProvider(
            LocalWaptPrivateKeySecretPromptResult.Confirmed("local-secret"));
        var service = new WaptBridgeExecutionService(runner, promptProvider);

        var result = await service.RunJsonAsync<WaptInventorySnapshot>(
            CreateAutomaticLocalModeSettings(tempDirectory),
            "la synchronisation WAPT");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, runner.Requests.Count);
        Assert.Equal(
            "local-secret",
            runner.Requests[1].EnvironmentVariables[WaptBridgeEnvironmentVariables.LocalPrivateKeySecret]);
        var promptRequest = Assert.Single(promptProvider.PromptRequests);
        Assert.Equal(LocalWaptPrivateKeySecretPromptReason.SecretRequired, promptRequest.Reason);
    }

    [Fact]
    public async Task RunJsonAsync_ReplacesCachedSecret_WhenLocalSecretIsInvalid()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var runner = new SequencedBridgeRunner(
            BridgeExecutionResult<WaptInventorySnapshot>.Failure(
                BridgeExecutionFailureKind.ProcessFailed,
                "The external process returned a non-zero exit code (2).",
                string.Empty,
                "[error] The local WAPT private key secret was rejected while unlocking the detected encrypted private key. error_code=local_wapt_private_key_secret_invalid",
                2,
                TimeSpan.FromMilliseconds(10)),
            BridgeExecutionResult<WaptInventorySnapshot>.Success(
                CreateSnapshot(),
                "{}",
                string.Empty,
                0,
                TimeSpan.FromMilliseconds(5)));
        var promptProvider = new StubLocalWaptPrivateKeySecretProvider(
            LocalWaptPrivateKeySecretPromptResult.Confirmed("replacement-secret"));
        promptProvider.SeedCurrentSecret("stale-secret");
        var service = new WaptBridgeExecutionService(runner, promptProvider);

        var result = await service.RunJsonAsync<WaptInventorySnapshot>(
            CreateAutomaticLocalModeSettings(tempDirectory),
            "le test de connexion");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, runner.Requests.Count);
        Assert.Equal("stale-secret", runner.Requests[0].EnvironmentVariables[WaptBridgeEnvironmentVariables.LocalPrivateKeySecret]);
        Assert.Equal(
            "replacement-secret",
            runner.Requests[1].EnvironmentVariables[WaptBridgeEnvironmentVariables.LocalPrivateKeySecret]);
        Assert.Equal(1, promptProvider.ForgetCallCount);
        var promptRequest = Assert.Single(promptProvider.PromptRequests);
        Assert.Equal(LocalWaptPrivateKeySecretPromptReason.InvalidSecret, promptRequest.Reason);
    }

    [Fact]
    public async Task RunJsonAsync_ReturnsCancelled_WhenUserCancelsLocalSecretPrompt()
    {
        using var tempDirectory = new TempDirectory();
        using var environmentScope = CreateAutomaticLocalModeEnvironment(tempDirectory);
        var runner = new SequencedBridgeRunner(
            BridgeExecutionResult<WaptInventorySnapshot>.Failure(
                BridgeExecutionFailureKind.ProcessFailed,
                "The external process returned a non-zero exit code (2).",
                string.Empty,
                "[error] The local WAPT private key secret is required to unlock the detected encrypted private key. error_code=local_wapt_private_key_secret_required",
                2,
                TimeSpan.FromMilliseconds(10)));
        var promptProvider = new StubLocalWaptPrivateKeySecretProvider(
            LocalWaptPrivateKeySecretPromptResult.Cancelled());
        var service = new WaptBridgeExecutionService(runner, promptProvider);

        var result = await service.RunJsonAsync<WaptInventorySnapshot>(
            CreateAutomaticLocalModeSettings(tempDirectory),
            "la synchronisation WAPT");

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeExecutionFailureKind.Cancelled, result.FailureKind);
        Assert.Single(runner.Requests);
        Assert.Single(promptProvider.PromptRequests);
    }

    private static WaptInventorySnapshot CreateSnapshot()
    {
        return new WaptInventorySnapshot
        {
            ContractVersion = WaptInventorySnapshot.CurrentContractVersion,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            Machines = [new WaptMachineSnapshot { Hostname = "PC-LOCAL-01", Packages = [] }],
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
            TimeoutSeconds = 90,
            VerifySsl = true,
        };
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

    private sealed class SequencedBridgeRunner : IBridgeRunner
    {
        private readonly Queue<BridgeExecutionResult<WaptInventorySnapshot>> _results;

        public SequencedBridgeRunner(params BridgeExecutionResult<WaptInventorySnapshot>[] results)
        {
            _results = new Queue<BridgeExecutionResult<WaptInventorySnapshot>>(results);
        }

        public List<BridgeExecutionRequest> Requests { get; } = [];

        public Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(BridgeExecutionRequest request, CancellationToken cancellationToken = default)
        {
            if (typeof(TResponse) != typeof(WaptInventorySnapshot))
            {
                throw new InvalidOperationException($"Unexpected bridge payload type: {typeof(TResponse).FullName}");
            }

            Requests.Add(request);
            return Task.FromResult((BridgeExecutionResult<TResponse>)(object)_results.Dequeue());
        }
    }

    private sealed class StubLocalWaptPrivateKeySecretProvider : ILocalWaptPrivateKeySecretProvider
    {
        private readonly Queue<LocalWaptPrivateKeySecretPromptResult> _promptResults;
        private string? _currentSecret;

        public StubLocalWaptPrivateKeySecretProvider(params LocalWaptPrivateKeySecretPromptResult[] promptResults)
        {
            _promptResults = new Queue<LocalWaptPrivateKeySecretPromptResult>(promptResults);
        }

        public List<LocalWaptPrivateKeySecretPromptRequest> PromptRequests { get; } = [];

        public int ForgetCallCount { get; private set; }

        public string? GetCurrentSecret()
        {
            return _currentSecret;
        }

        public void SeedCurrentSecret(string secret)
        {
            _currentSecret = secret;
        }

        public void ForgetCurrentSecret()
        {
            ForgetCallCount++;
            _currentSecret = null;
        }

        public Task<LocalWaptPrivateKeySecretPromptResult> PromptAsync(
            LocalWaptPrivateKeySecretPromptRequest request,
            CancellationToken cancellationToken = default)
        {
            PromptRequests.Add(request);
            var result = _promptResults.Dequeue();
            if (result.IsConfirmed)
            {
                _currentSecret = result.Secret;
            }

            return Task.FromResult(result);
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
}