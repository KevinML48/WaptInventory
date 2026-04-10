using WaptInventory.Core.Services;

namespace WaptInventory.Core.Settings;

public sealed class WaptBridgeCommandSettings
{
    public string? ExecutablePath { get; init; }

    public string PythonExecutablePath { get; init; } = "python.exe";

    public string? ScriptPath { get; init; }

    public string[] Arguments { get; init; } = Array.Empty<string>();

    public string? WorkingDirectory { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(90);

    public BridgeExecutionRequest CreateExecutionRequest(IReadOnlyDictionary<string, string>? environmentVariables = null)
    {
        var resolvedWorkingDirectory = ResolveWorkingDirectory(WorkingDirectory);

        if (!string.IsNullOrWhiteSpace(ScriptPath))
        {
            var resolvedScriptPath = ResolveFilePath(
                ScriptPath,
                resolvedWorkingDirectory,
                "Le script Python du bridge est introuvable.");
            var resolvedPythonExecutablePath = ResolvePythonExecutablePath(PythonExecutablePath, resolvedWorkingDirectory);

            return BridgeExecutionRequest.ForPythonScript(
                resolvedPythonExecutablePath,
                resolvedScriptPath,
                Arguments,
                resolvedWorkingDirectory,
                Timeout,
                environmentVariables);
        }

        if (!string.IsNullOrWhiteSpace(ExecutablePath))
        {
            var resolvedExecutablePath = ResolveExecutablePath(
                ExecutablePath,
                resolvedWorkingDirectory,
                "L'executable du bridge est introuvable.");

            return BridgeExecutionRequest.ForExecutable(
                resolvedExecutablePath,
                Arguments,
                resolvedWorkingDirectory,
                Timeout,
                environmentVariables);
        }

        throw new InvalidOperationException(
            "Le bridge WAPT n'est pas configure. Renseignez soit un executable bridge, soit un script Python bridge.");
    }

    private static string? ResolveWorkingDirectory(string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory))
        {
            return null;
        }

        var resolvedWorkingDirectory = Path.GetFullPath(workingDirectory.Trim());

        if (!Directory.Exists(resolvedWorkingDirectory))
        {
            throw new InvalidOperationException(
                $"Le repertoire de travail configure pour le bridge est introuvable: {resolvedWorkingDirectory}");
        }

        return resolvedWorkingDirectory;
    }

    private static string ResolvePythonExecutablePath(string pythonExecutablePath, string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(pythonExecutablePath))
        {
            throw new InvalidOperationException(
                "Le binaire Python requis pour executer le script bridge n'est pas configure.");
        }

        return ResolveExecutablePath(
            pythonExecutablePath,
            workingDirectory,
            "Le binaire Python requis pour executer le script bridge est introuvable.");
    }

    private static string ResolveExecutablePath(
        string executablePath,
        string? workingDirectory,
        string missingFileMessage)
    {
        var resolvedExecutablePath = TryResolveFileSystemPath(executablePath, workingDirectory);
        if (!string.IsNullOrWhiteSpace(resolvedExecutablePath))
        {
            return resolvedExecutablePath;
        }

        resolvedExecutablePath = TryResolveFromPathEnvironment(executablePath);
        if (!string.IsNullOrWhiteSpace(resolvedExecutablePath))
        {
            return resolvedExecutablePath;
        }

        throw new InvalidOperationException($"{missingFileMessage} Valeur configuree: {executablePath}");
    }

    private static string ResolveFilePath(
        string filePath,
        string? workingDirectory,
        string missingFileMessage)
    {
        var resolvedFilePath = TryResolveFileSystemPath(filePath, workingDirectory);
        if (!string.IsNullOrWhiteSpace(resolvedFilePath))
        {
            return resolvedFilePath;
        }

        throw new InvalidOperationException($"{missingFileMessage} Valeur configuree: {filePath}");
    }

    private static string? TryResolveFileSystemPath(string path, string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        foreach (var candidate in EnumeratePathCandidates(path, workingDirectory))
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IEnumerable<string> EnumeratePathCandidates(string path, string? workingDirectory)
    {
        var trimmedPath = path.Trim();

        if (Path.IsPathRooted(trimmedPath))
        {
            yield return Path.GetFullPath(trimmedPath);
            yield break;
        }

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            yield return Path.GetFullPath(Path.Combine(workingDirectory, trimmedPath));
        }

        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, trimmedPath));
        yield return Path.GetFullPath(trimmedPath);
    }

    private static string? TryResolveFromPathEnvironment(string executableName)
    {
        if (string.IsNullOrWhiteSpace(executableName))
        {
            return null;
        }

        var searchDirectories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var executableCandidates = GetExecutableCandidates(executableName);

        foreach (var directoryPath in searchDirectories)
        {
            foreach (var executableCandidate in executableCandidates)
            {
                var candidate = Path.Combine(directoryPath, executableCandidate);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> GetExecutableCandidates(string executableName)
    {
        yield return executableName;

        if (!OperatingSystem.IsWindows() || Path.HasExtension(executableName))
        {
            yield break;
        }

        var pathExtensions = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.BAT;.CMD")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var pathExtension in pathExtensions)
        {
            yield return executableName + pathExtension;
        }
    }
}