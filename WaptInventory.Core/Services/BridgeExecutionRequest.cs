namespace WaptInventory.Core.Services;

public sealed class BridgeExecutionRequest
{
    private BridgeExecutionRequest(
        string executablePath,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        TimeSpan? timeout,
        IReadOnlyDictionary<string, string> environmentVariables)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        if (timeout is { } configuredTimeout && configuredTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be greater than zero.");
        }

        ExecutablePath = executablePath;
        Arguments = arguments;
        WorkingDirectory = workingDirectory;
        Timeout = timeout;
        EnvironmentVariables = environmentVariables;
    }

    public string ExecutablePath { get; }

    public IReadOnlyList<string> Arguments { get; }

    public string? WorkingDirectory { get; }

    public TimeSpan? Timeout { get; }

    public IReadOnlyDictionary<string, string> EnvironmentVariables { get; }

    public static BridgeExecutionRequest ForExecutable(
        string executablePath,
        IEnumerable<string>? arguments = null,
        string? workingDirectory = null,
        TimeSpan? timeout = null,
        IReadOnlyDictionary<string, string>? environmentVariables = null)
    {
        return new BridgeExecutionRequest(
            executablePath,
            CreateArgumentList(arguments),
            ResolveWorkingDirectory(workingDirectory, executablePath),
            timeout,
            CreateEnvironmentVariables(environmentVariables));
    }

    public static BridgeExecutionRequest ForPythonScript(
        string pythonExecutablePath,
        string scriptPath,
        IEnumerable<string>? scriptArguments = null,
        string? workingDirectory = null,
        TimeSpan? timeout = null,
        IReadOnlyDictionary<string, string>? environmentVariables = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptPath);

        var arguments = new List<string> { scriptPath };

        if (scriptArguments is not null)
        {
            arguments.AddRange(scriptArguments);
        }

        return new BridgeExecutionRequest(
            pythonExecutablePath,
            arguments.AsReadOnly(),
            ResolveWorkingDirectory(workingDirectory, scriptPath),
            timeout,
            CreateEnvironmentVariables(environmentVariables));
    }

    private static IReadOnlyList<string> CreateArgumentList(IEnumerable<string>? arguments)
    {
        return arguments is null
            ? Array.Empty<string>()
            : arguments.ToArray();
    }

    private static string? ResolveWorkingDirectory(string? workingDirectory, string pathCandidate)
    {
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            return workingDirectory;
        }

        return Path.IsPathRooted(pathCandidate)
            ? Path.GetDirectoryName(pathCandidate)
            : null;
    }

    private static IReadOnlyDictionary<string, string> CreateEnvironmentVariables(IReadOnlyDictionary<string, string>? environmentVariables)
    {
        if (environmentVariables is null || environmentVariables.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        return environmentVariables
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Key))
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Value))
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
    }
}