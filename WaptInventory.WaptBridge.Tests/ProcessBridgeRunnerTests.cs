using System.Diagnostics;
using WaptInventory.Core.Services;
using WaptInventory.WaptBridge.Services;
using WaptInventory.WaptBridge.Settings;
using Xunit;

namespace WaptInventory.WaptBridge.Tests;

public sealed class ProcessBridgeRunnerTests
{
    [Fact]
    public async Task RunJsonAsync_ReturnsPayload_WhenStdoutContainsValidJson()
    {
        using var tempDirectory = new TempDirectory();
        var runner = CreateRunner(tempDirectory);
        var request = ShellCommandHelper.CreateRequest(
            ShellCommandHelper.WriteStdout("{\"contractVersion\":\"1.0\",\"generatedAtUtc\":\"2026-04-03T10:15:00Z\",\"machines\":[{\"hostname\":\"PC-01\",\"packages\":[]}]}") ,
            TimeSpan.FromSeconds(5));

        var result = await runner.RunJsonAsync<WaptInventorySnapshot>(request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Payload);
        Assert.Equal("1.0", result.Payload!.ContractVersion);
        Assert.Single(result.Payload.Machines);
        Assert.Equal("PC-01", result.Payload.Machines[0].Hostname);
        Assert.Equal(BridgeExecutionFailureKind.None, result.FailureKind);
    }

    [Fact]
    public async Task RunJsonAsync_IgnoresUnknownFields_WhenStdoutContainsAdditionalProperties()
    {
        using var tempDirectory = new TempDirectory();
        var runner = CreateRunner(tempDirectory);
        var request = ShellCommandHelper.CreateRequest(
            ShellCommandHelper.WriteStdout("{\"contractVersion\":\"1.0\",\"generatedAtUtc\":\"2026-04-03T10:15:00Z\",\"extraRoot\":\"ignored\",\"machines\":[{\"hostname\":\"PC-01\",\"extraMachine\":123,\"packages\":[{\"identifier\":\"pkg-01\",\"installedVersion\":\"1.0.0\",\"extraPackage\":true}]}]}") ,
            TimeSpan.FromSeconds(5));

        var result = await runner.RunJsonAsync<WaptInventorySnapshot>(request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Payload);
        Assert.Single(result.Payload!.Machines);
        Assert.Equal("PC-01", result.Payload.Machines[0].Hostname);
        Assert.Single(result.Payload.Machines[0].Packages);
        Assert.Equal("pkg-01", result.Payload.Machines[0].Packages[0].Identifier);
    }

    [Fact]
    public async Task RunJsonAsync_ReturnsInvalidJsonFailure_WhenStdoutContainsMalformedJson()
    {
        using var tempDirectory = new TempDirectory();
        var runner = CreateRunner(tempDirectory);
        var request = ShellCommandHelper.CreateRequest(
            ShellCommandHelper.WriteStdout("{\"contractVersion\":\"1.0\",\"machines\": ["),
            TimeSpan.FromSeconds(5));

        var result = await runner.RunJsonAsync<WaptInventorySnapshot>(request);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Payload);
        Assert.Equal(BridgeExecutionFailureKind.InvalidJson, result.FailureKind);
        Assert.Contains("expected JSON payload", result.FailureMessage!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunJsonAsync_ReturnsNoOutputFailure_WhenStdoutIsEmpty()
    {
        using var tempDirectory = new TempDirectory();
        var runner = CreateRunner(tempDirectory);
        var request = ShellCommandHelper.CreateRequest(
            ShellCommandHelper.ExitWithoutOutput(),
            TimeSpan.FromSeconds(5));

        var result = await runner.RunJsonAsync<WaptInventorySnapshot>(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeExecutionFailureKind.NoOutput, result.FailureKind);
        Assert.Null(result.Payload);
    }

    [Fact]
    public async Task RunJsonAsync_ReturnsTimeoutFailure_WhenProcessExceedsTimeout()
    {
        using var tempDirectory = new TempDirectory();
        var runner = CreateRunner(tempDirectory);
        var request = ShellCommandHelper.CreateRequest(
            ShellCommandHelper.Sleep(TimeSpan.FromSeconds(2)),
            TimeSpan.FromMilliseconds(250));

        var result = await runner.RunJsonAsync<WaptInventorySnapshot>(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeExecutionFailureKind.Timeout, result.FailureKind);
        Assert.NotNull(result.FailureMessage);
    }

    [Fact]
    public async Task RunJsonAsync_KillsChildProcessTree_WhenProcessExceedsTimeout()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var tempDirectory = new TempDirectory();
        var runner = CreateRunner(tempDirectory);
        var childPidFilePath = Path.Combine(tempDirectory.Path, "bridge-child.pid");
        var request = ShellCommandHelper.CreateRequest(
            ShellCommandHelper.SpawnChildProcessAndSleep(childPidFilePath),
            TimeSpan.FromSeconds(5));

        var result = await runner.RunJsonAsync<WaptInventorySnapshot>(request);
        var childProcessId = TryParseProcessId(result.StandardOutput) ?? await ReadPidFileAsync(childPidFilePath);

        try
        {
            Assert.False(result.IsSuccess);
            Assert.Equal(BridgeExecutionFailureKind.Timeout, result.FailureKind);
            Assert.NotNull(childProcessId);
            Assert.False(IsProcessRunning(childProcessId!.Value));
        }
        finally
        {
            KillProcessIfRunning(childProcessId);
        }
    }

    private static ProcessBridgeRunner CreateRunner(TempDirectory tempDirectory)
    {
        return new ProcessBridgeRunner(new BridgeRunnerSettings
        {
            DefaultTimeout = TimeSpan.FromSeconds(5),
            LogFilePath = Path.Combine(tempDirectory.Path, "waptbridge-tests.log"),
        });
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

    private static class ShellCommandHelper
    {
        public static BridgeExecutionRequest CreateRequest(string command, TimeSpan timeout)
        {
            return OperatingSystem.IsWindows()
                ? BridgeExecutionRequest.ForExecutable(
                    GetWindowsPowerShellPath(),
                    ["-NoProfile", "-NonInteractive", "-Command", command],
                    timeout: timeout)
                : BridgeExecutionRequest.ForExecutable(
                    "/bin/sh",
                    ["-c", command],
                    timeout: timeout);
        }

        public static string WriteStdout(string value)
        {
            return OperatingSystem.IsWindows()
                ? $"[Console]::Out.Write('{EscapePowerShellLiteral(value)}')"
                : $"printf '%s' '{EscapePosixLiteral(value)}'";
        }

        public static string ExitWithoutOutput()
        {
            return OperatingSystem.IsWindows()
                ? "exit 0"
                : "exit 0";
        }

        public static string Sleep(TimeSpan duration)
        {
            var milliseconds = Math.Max(1, (int)Math.Ceiling(duration.TotalMilliseconds));
            return OperatingSystem.IsWindows()
                ? $"Start-Sleep -Milliseconds {milliseconds}"
                : $"sleep {Math.Max(1, (int)Math.Ceiling(duration.TotalSeconds))}";
        }

        public static string SpawnChildProcessAndSleep(string childPidFilePath)
        {
            var escapedPath = EscapePowerShellLiteral(childPidFilePath);
            var escapedPowerShellPath = EscapePowerShellLiteral(GetWindowsPowerShellPath());
            return $"$pidFile = '{escapedPath}'; "
                + "$childCommand = \"Set-Content -Path '$pidFile' -Value $PID; Start-Sleep -Seconds 30\"; "
                + $"$null = Start-Process -FilePath '{escapedPowerShellPath}' -ArgumentList '-NoProfile','-NonInteractive','-Command',$childCommand -WindowStyle Hidden; "
                + "while (-not (Test-Path $pidFile)) { Start-Sleep -Milliseconds 50 }; "
                + "Start-Sleep -Seconds 30";
        }

        private static string GetWindowsPowerShellPath()
        {
            var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var candidate = System.IO.Path.Combine(systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            return File.Exists(candidate) ? candidate : "powershell.exe";
        }

        private static string EscapePowerShellLiteral(string value)
        {
            return value.Replace("'", "''", StringComparison.Ordinal);
        }

        private static string EscapePosixLiteral(string value)
        {
            return value.Replace("'", "'\"'\"'", StringComparison.Ordinal);
        }
    }

    private static int? TryParseProcessId(string standardOutput)
    {
        foreach (var line in standardOutput.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(line.Trim(), out var processId))
            {
                return processId;
            }
        }

        return null;
    }

    private static async Task<int?> ReadPidFileAsync(string pidFilePath)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            if (File.Exists(pidFilePath))
            {
                var content = await File.ReadAllTextAsync(pidFilePath);
                if (int.TryParse(content.Trim(), out var processId))
                {
                    return processId;
                }
            }

            await Task.Delay(100);
        }

        return null;
    }

    private static bool IsProcessRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static void KillProcessIfRunning(int? processId)
    {
        if (!processId.HasValue)
        {
            return;
        }

        try
        {
            using var process = Process.GetProcessById(processId.Value);
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(2000);
            }
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }
}