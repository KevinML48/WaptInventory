using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Xunit;

namespace WaptInventory.WaptBridge.Tests;

public sealed class WaptInventoryBridgeScriptTests
{
    [Fact]
    public async Task ConfigurationTest_UsesPasswordEnvFallbackForPkcs12()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var pkcs12Path = Path.Combine(tempDirectory.Path, "client-test.p12");
        CreatePkcs12Certificate(pkcs12Path, "integration-secret");

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            [
                "--configuration-test",
                "--server-url",
                "https://127.0.0.1:1/",
                "--client-pkcs12",
                pkcs12Path,
                "--password-env",
                "WAPT_TEST_PFX_PASSWORD",
                "--timeout",
                "2",
            ],
            new Dictionary<string, string>
            {
                ["WAPT_TEST_PFX_PASSWORD"] = "integration-secret",
            });

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Unable to reach the WAPT server", result.StandardError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password loaded", result.StandardError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not a valid PKCS#12", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfigurationTest_ReturnsClearError_WhenPkcs12PasswordLoadedFromPasswordEnvIsRejected()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var pkcs12Path = Path.Combine(tempDirectory.Path, "client-test.p12");
        CreatePkcs12Certificate(pkcs12Path, "integration-secret");

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            [
                "--configuration-test",
                "--server-url",
                "https://127.0.0.1:1/",
                "--client-pkcs12",
                pkcs12Path,
                "--password-env",
                "WAPT_TEST_PFX_PASSWORD",
                "--timeout",
                "2",
            ],
            new Dictionary<string, string>
            {
                ["WAPT_TEST_PFX_PASSWORD"] = "wrong-secret",
            });

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("password loaded from environment variable WAPT_TEST_PFX_PASSWORD was rejected", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfigurationTest_UsesLocalWaptRuntime_WhenAutomaticLocalModeIsSelected()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
    var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            [
                "--configuration-test",
            ],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
            });

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("PC-LOCAL-01", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("host-01", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfigurationTest_ReturnsAdminCredentialsRequiredError_WhenAutomaticLocalModeNeedsSupplementalAdminCredentials()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
    var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--configuration-test"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
            });

        Assert.Equal(4, result.ExitCode);
        Assert.Contains("error_code=local_wapt_admin_credentials_required", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfigurationTest_ReturnsAdminCredentialsInvalidError_WhenAutomaticLocalModeAdminCredentialsAreRejected()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
    var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--configuration-test"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "wrong-secret",
            });

        Assert.Equal(4, result.ExitCode);
        Assert.Contains("error_code=local_wapt_admin_credentials_invalid", result.StandardError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("wrong-secret", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfigurationTest_ReturnsLocalCertificateRefusedError_WhenNativeWaptGetReportsSslCertificateError()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--configuration-test"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
                ["WAPTINVENTORY_FAKE_NATIVE_CERTIFICATE_REFUSED"] = "1",
            });

        Assert.Equal(4, result.ExitCode);
        Assert.Contains("error_code=local_wapt_client_certificate_refused", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfigurationTest_ReturnsClearError_WhenAutomaticLocalModeHasNoUsableLocalConfig()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = Path.Combine(tempDirectory.Path, "fake-wapt-runtime");
        Directory.CreateDirectory(fakeRuntimeDirectory);
        File.WriteAllText(
            Path.Combine(fakeRuntimeDirectory, "common.py"),
            "class FakeWaptServer:\n"
            + "    def __init__(self):\n"
            + "        self.server_url = 'https://fake.example.local'\n"
            + "        self.verify_cert = True\n"
            + "        self.client_certificate = None\n"
            + "        self.client_private_key = None\n"
            + "        self.private_key_password_callback = None\n"
            + "    def get_requests_session(self):\n"
            + "        raise RuntimeError('should not be called')\n"
            + "class Wapt:\n"
            + "    def __init__(self, config_filename=None, disable_update_server_status=True):\n"
            + "        self.config_filename = config_filename\n"
            + "        self.personal_certificate_path = None\n"
            + "        self._waptserver = FakeWaptServer()\n"
            + "    @property\n"
            + "    def waptserver(self):\n"
            + "        return self._waptserver\n");

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            [
                "--configuration-test",
            ],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = Path.Combine(tempDirectory.Path, "missing-waptconsole.ini"),
            });

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("No local WAPT configuration file was found", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfigurationTest_ReturnsSecretRequiredError_WhenAutomaticLocalModeNeedsEncryptedKeySecret()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
    var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--configuration-test"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
            });

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("error_code=local_wapt_private_key_secret_required", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfigurationTest_ReturnsSecretInvalidError_WhenAutomaticLocalModeSecretIsWrong()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
    var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--configuration-test"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "wrong-secret",
            });

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("error_code=local_wapt_private_key_secret_invalid", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CollectSnapshot_Continues_WhenInstalledPackagesPayloadIsNotJsonArrayForOneHost()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--timeout", "1"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
                ["WAPTINVENTORY_FAKE_HOST_NON_ARRAY_HOST"] = "host-02",
            });

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("installed_packages payload for host host-02 is not a JSON array", result.StandardError, StringComparison.OrdinalIgnoreCase);

        using var snapshot = JsonDocument.Parse(result.StandardOutput);
        Assert.Equal(0, GetMachinePackages(snapshot, "host-02").GetArrayLength());
        Assert.Single(GetMachinePackages(snapshot, "host-01").EnumerateArray());
    }

    [Fact]
    public async Task CollectSnapshot_ParsesNativeWaptOutput_WhenNoisePrecedesJsonPayload()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--timeout", "1"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
                ["WAPTINVENTORY_FAKE_HOST_NOISY_JSON_HOST"] = "host-03",
            });

        Assert.Equal(0, result.ExitCode);

        using var snapshot = JsonDocument.Parse(result.StandardOutput);
        var packages = GetMachinePackages(snapshot, "host-03");
        Assert.Single(packages.EnumerateArray());
        Assert.Equal("cd48-host-03", packages[0].GetProperty("identifier").GetString());
    }

    [Fact]
    public async Task CollectSnapshot_FiltersInstalledPackagesByPrefix_WhenPackagePrefixIsRequested()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--package-prefix", "cd48", "--timeout", "1"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
                ["WAPTINVENTORY_FAKE_MIXED_PACKAGES"] = "1",
            });

        Assert.Equal(0, result.ExitCode);

        using var snapshot = JsonDocument.Parse(result.StandardOutput);
        var packages = GetMachinePackages(snapshot, "host-01");
        Assert.Single(packages.EnumerateArray());
        Assert.Equal("cd48-host-01", packages[0].GetProperty("identifier").GetString());
    }

    [Fact]
    public async Task CollectSnapshot_CleansChildProcesses_WhenInstalledPackagesRequestTimesOut()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);
        var childPidFilePath = Path.Combine(tempDirectory.Path, "timed-out-child.pid");

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--timeout", "0.5"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
                ["WAPTINVENTORY_FAKE_HOST_TIMEOUT_HOST"] = "host-02",
                ["WAPTINVENTORY_FAKE_CHILD_PID_FILE"] = childPidFilePath,
            });

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("timed out", result.StandardError, StringComparison.OrdinalIgnoreCase);

        var childPid = await ReadPidFileAsync(childPidFilePath);
        try
        {
            Assert.NotNull(childPid);
            Assert.False(IsProcessRunning(childPid!.Value));
        }
        finally
        {
            KillProcessIfRunning(childPid);
        }
    }

    [Fact]
    public async Task CollectSnapshot_Continues_WhenSomeHostsReportInstalledPackageWarnings()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);
        var childPidFilePath = Path.Combine(tempDirectory.Path, "warning-child.pid");

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--timeout", "0.5"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
                ["WAPTINVENTORY_FAKE_HOST_NON_ARRAY_HOST"] = "host-02",
                ["WAPTINVENTORY_FAKE_HOST_TIMEOUT_HOST"] = "host-03",
                ["WAPTINVENTORY_FAKE_CHILD_PID_FILE"] = childPidFilePath,
            });

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("installed_packages payload for host host-02 is not a JSON array", result.StandardError, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("host host-03", result.StandardError, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("synchronization continues with the valid hosts", result.StandardError, StringComparison.OrdinalIgnoreCase);

        using var snapshot = JsonDocument.Parse(result.StandardOutput);
        Assert.Single(GetMachinePackages(snapshot, "host-01").EnumerateArray());
        Assert.Equal(0, GetMachinePackages(snapshot, "host-02").GetArrayLength());
        Assert.Equal(0, GetMachinePackages(snapshot, "host-03").GetArrayLength());

        var childPid = await ReadPidFileAsync(childPidFilePath);
        try
        {
            Assert.NotNull(childPid);
            Assert.False(IsProcessRunning(childPid!.Value));
        }
        finally
        {
            KillProcessIfRunning(childPid);
        }
    }

    [Fact]
    public async Task CollectSnapshot_LoadsOnlyRecentLimitedHosts_WhenRecentFirstAndHostLimitAreRequested()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--host-limit", "2", "--max-workers", "2", "--recent-first", "--timeout", "1"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
            });

        Assert.Equal(0, result.ExitCode);

        using var snapshot = JsonDocument.Parse(result.StandardOutput);
        Assert.Equal(new[] { "host-03", "host-02" }, GetMachineHostIds(snapshot));
        Assert.DoesNotContain("host-01", GetMachineHostIds(snapshot));
        Assert.Equal("cd48-host-03", GetMachinePackages(snapshot, "host-03")[0].GetProperty("identifier").GetString());
        Assert.Equal("cd48-host-02", GetMachinePackages(snapshot, "host-02")[0].GetProperty("identifier").GetString());
    }

    [Fact]
    public async Task CollectSnapshot_ReturnsMachinesWithoutPackages_WhenMachinesOnlyIsRequested()
    {
        var pythonExecutablePath = TryResolveWorkspacePythonExecutablePath();
        if (pythonExecutablePath is null)
        {
            return;
        }

        var scriptPath = ResolveBridgeScriptPath();
        using var tempDirectory = new TempDirectory();
        var fakeRuntimeDirectory = CreateEncryptedLocalRuntime(tempDirectory, pythonExecutablePath);
        var fakeConfigPath = CreateEncryptedLocalConfig(tempDirectory);

        var result = await RunBridgeScriptAsync(
            pythonExecutablePath,
            scriptPath,
            ["--machines-only", "--timeout", "1"],
            new Dictionary<string, string>
            {
                ["WAPTINVENTORY_WAPT_AUTHENTICATION_MODE"] = "AutomaticFromLocalWapt",
                ["WAPTINVENTORY_WAPT_RUNTIME_DIR"] = fakeRuntimeDirectory,
                ["WAPTINVENTORY_WAPT_CONFIG_PATH"] = fakeConfigPath,
                ["WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET"] = "local-secret",
                ["WAPTINVENTORY_WAPT_USERNAME"] = "admin-wapt",
                ["WAPT_PASSWORD"] = "admin-secret",
            });

        Assert.Equal(0, result.ExitCode);

        using var snapshot = JsonDocument.Parse(result.StandardOutput);
        Assert.Empty(GetMachinePackages(snapshot, "host-01").EnumerateArray());
        Assert.Empty(GetMachinePackages(snapshot, "host-02").EnumerateArray());
        Assert.Empty(GetMachinePackages(snapshot, "host-03").EnumerateArray());
    }

    private static string? TryResolveWorkspacePythonExecutablePath()
    {
        var repositoryRoot = ResolveRepositoryRoot();
        var pythonExecutablePath = Path.Combine(repositoryRoot, ".venv", "Scripts", "python.exe");
        return File.Exists(pythonExecutablePath) ? pythonExecutablePath : null;
    }

    private static string ResolveBridgeScriptPath()
    {
        return Path.Combine(ResolveRepositoryRoot(), "WaptInventory.WaptBridge", "scripts", "wapt_inventory_bridge.py");
    }

    private static string ResolveRepositoryRoot()
    {
        var currentDirectory = new DirectoryInfo(AppContext.BaseDirectory);
        while (currentDirectory is not null)
        {
            if (File.Exists(Path.Combine(currentDirectory.FullName, "WaptInventory.sln")))
            {
                return currentDirectory.FullName;
            }

            currentDirectory = currentDirectory.Parent;
        }

        throw new InvalidOperationException("Unable to locate the WaptInventory repository root.");
    }

    private static string CreateEncryptedLocalRuntime(TempDirectory tempDirectory, string pythonExecutablePath)
    {
        var fakeRuntimeDirectory = Path.Combine(tempDirectory.Path, "fake-wapt-runtime");
        var fakeWaptScriptPath = Path.Combine(fakeRuntimeDirectory, "fake-wapt-get.py");
        var fakeWaptCommandPath = Path.Combine(fakeRuntimeDirectory, "wapt-get.cmd");
        Directory.CreateDirectory(fakeRuntimeDirectory);
        File.WriteAllText(
            Path.Combine(fakeRuntimeDirectory, "common.py"),
            "raise RuntimeError('native local WAPT path should not import common.py when wapt-get is available')\n");
        File.WriteAllText(
            fakeWaptScriptPath,
            """
import json
import os
import subprocess
import sys
import time
from urllib.parse import parse_qs, urlparse

args = [arg.strip().strip(chr(34)) for arg in sys.argv[1:]]


def get_option(prefix):
    for arg in args:
        if arg.startswith(prefix):
            return arg[len(prefix):]
    return None


def load_secret(path):
    if not path or not os.path.isfile(path):
        return None
    with open(path, "r", encoding="utf-8", errors="replace") as handle:
        lines = [line.strip() for line in handle.readlines() if line.strip()]
    return lines[0] if lines else ""


def get_request_action():
    return args[-1] if args else ""


def get_request_query():
    return parse_qs(urlparse(get_request_action()).query)


def get_request_host_id():
    values = get_request_query().get("uuid")
    return values[0] if values else ""


def build_hosts_payload():
    hosts = [
        {"uuid": "host-01", "computer_name": "PC-LOCAL-01", "last_seen_on": "2026-04-01T08:00:00Z"},
        {"uuid": "host-02", "computer_name": "PC-LOCAL-02", "last_seen_on": "2026-04-04T08:00:00Z"},
        {"uuid": "host-03", "computer_name": "PC-LOCAL-03", "last_seen_on": "2026-04-05T08:00:00Z"},
    ]

    recent_first_value = "".join(
        get_request_query().get("sort", [])
        + get_request_query().get("orderby", [])
        + get_request_query().get("order_by", [])
    ).lower()
    if "last_seen_on" in recent_first_value:
        hosts.sort(key=lambda host: host["last_seen_on"], reverse=True)

    limit_values = get_request_query().get("limit")
    if limit_values:
        try:
            limit = int(limit_values[0])
            return hosts[:limit]
        except ValueError:
            pass

    return hosts


def build_packages_payload(host_id):
    if os.getenv("WAPTINVENTORY_FAKE_MIXED_PACKAGES") == "1":
        return [
            {"package": "legacy-" + host_id, "version": "9.0.0"},
            {"package": "cd48-" + host_id, "version": "1.0.0"},
        ]

    return [{"package": "cd48-" + host_id, "version": "1.0.0"}]


def spawn_sleeping_child():
    child_pid_file = os.getenv("WAPTINVENTORY_FAKE_CHILD_PID_FILE")
    child_code = (
        "import os, sys, time; "
        "path = sys.argv[1] if len(sys.argv) > 1 else ''; "
        "open(path, 'w', encoding='utf-8').write(str(os.getpid())) if path else None; "
        "time.sleep(30)"
    )
    child_args = [sys.executable, "-c", child_code]
    if child_pid_file:
        child_args.append(child_pid_file)

    popen_kwargs = {}
    if os.name == "nt" and hasattr(subprocess, "CREATE_NEW_PROCESS_GROUP"):
        popen_kwargs["creationflags"] = subprocess.CREATE_NEW_PROCESS_GROUP
    elif os.name != "nt":
        popen_kwargs["start_new_session"] = True

    subprocess.Popen(child_args, **popen_kwargs)


private_key_password = load_secret(get_option("--private-key-passwd="))
if private_key_password is None:
    sys.stderr.write("private key is encrypted, but no password\n")
    sys.exit(2)
if private_key_password != "local-secret":
    sys.stderr.write("bad decrypt secret=%s\n" % private_key_password)
    sys.exit(2)
if os.getenv("WAPTINVENTORY_FAKE_NATIVE_CERTIFICATE_REFUSED") == "1":
    sys.stderr.write("<html><title>400 The SSL certificate error</title></html>\n")
    sys.exit(1)
server_user = get_option("--wapt-server-user=")
server_password = get_option("--wapt-server-passwd=")
if not server_user or server_password is None:
    sys.stderr.write("HTTP 401 Unauthorized\n")
    sys.exit(1)
if server_user != "admin-wapt" or server_password != "admin-secret":
    sys.stderr.write("Authentication failed on server https://fake.example.local for action %s password=%s\n" % (get_request_action(), server_password))
    sys.exit(1)

request_action = get_request_action()
if "/api/v1/hosts" in request_action:
    sys.stdout.write(json.dumps({"success": True, "result": build_hosts_payload()}))
    sys.exit(0)

host_id = get_request_host_id()
if host_id == os.getenv("WAPTINVENTORY_FAKE_HOST_TIMEOUT_HOST"):
    spawn_sleeping_child()
    time.sleep(10)
    sys.exit(0)

if host_id == os.getenv("WAPTINVENTORY_FAKE_HOST_NON_ARRAY_HOST"):
    response_body = json.dumps({"success": True, "result": {"package": "broken"}})
else:
    response_body = json.dumps({"success": True, "result": build_packages_payload(host_id)})

if host_id == os.getenv("WAPTINVENTORY_FAKE_HOST_NOISY_JSON_HOST"):
    sys.stdout.write("native banner before json\n")
    sys.stdout.write("secondary diagnostic line\n")

sys.stdout.write(response_body)
""");
        File.WriteAllText(
            fakeWaptCommandPath,
            "@echo off\r\n"
            + "\"" + pythonExecutablePath + "\" \"" + fakeWaptScriptPath + "\" %*\r\n");
        return fakeRuntimeDirectory;
    }

    private static string CreateEncryptedLocalConfig(TempDirectory tempDirectory)
    {
        var certificatePath = Path.Combine(tempDirectory.Path, "client.crt");
        var privateKeyPath = Path.Combine(tempDirectory.Path, "client.pem");
        var configPath = Path.Combine(tempDirectory.Path, "waptconsole.ini");
        File.WriteAllText(certificatePath, "fake-cert");
        File.WriteAllText(privateKeyPath, "fake-key");
        File.WriteAllText(
            configPath,
            $"[global]\nwapt_server=https://fake.example.local\npersonal_certificate_path={certificatePath}\n");
        return configPath;
    }

    private static void CreatePkcs12Certificate(string filePath, string password)
    {
        using var rsa = RSA.Create(2048);
        var certificateRequest = new CertificateRequest(
            "CN=WaptInventory.Tests",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        certificateRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        certificateRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));

        using var certificate = certificateRequest.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(7));

        File.WriteAllBytes(filePath, certificate.Export(X509ContentType.Pkcs12, password));
    }

    private static async Task<ProcessResult> RunBridgeScriptAsync(
        string pythonExecutablePath,
        string scriptPath,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environmentVariables)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = pythonExecutablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        startInfo.ArgumentList.Add(scriptPath);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var environmentVariable in environmentVariables)
        {
            startInfo.Environment[environmentVariable.Key] = environmentVariable.Value;
        }

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        return new ProcessResult(
            process.ExitCode,
            await stdoutTask,
            await stderrTask);
    }

    private sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

    private static IReadOnlyList<string> GetMachineHostIds(JsonDocument snapshot)
    {
        return snapshot.RootElement
            .GetProperty("machines")
            .EnumerateArray()
            .Select(machine => machine.GetProperty("waptHostId").GetString() ?? string.Empty)
            .ToArray();
    }

    private static JsonElement GetMachinePackages(JsonDocument snapshot, string hostId)
    {
        foreach (var machine in snapshot.RootElement.GetProperty("machines").EnumerateArray())
        {
            if (string.Equals(machine.GetProperty("waptHostId").GetString(), hostId, StringComparison.Ordinal))
            {
                return machine.GetProperty("packages");
            }
        }

        throw new InvalidOperationException($"Machine with host id '{hostId}' was not found in the bridge snapshot.");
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