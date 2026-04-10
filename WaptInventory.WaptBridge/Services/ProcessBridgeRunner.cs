using System.Diagnostics;
using System.Text;
using System.Text.Json;
using WaptInventory.Core.Services;
using WaptInventory.WaptBridge.Settings;

namespace WaptInventory.WaptBridge.Services;

public sealed class ProcessBridgeRunner : IBridgeRunner
{
    private readonly BridgeRunnerSettings _settings;
    private readonly JsonSerializerOptions _jsonSerializerOptions;

    public ProcessBridgeRunner(BridgeRunnerSettings? settings = null, JsonSerializerOptions? jsonSerializerOptions = null)
    {
        _settings = settings ?? new BridgeRunnerSettings();
        _jsonSerializerOptions = jsonSerializerOptions ?? new JsonSerializerOptions
        {
            AllowTrailingCommas = false,
            PropertyNameCaseInsensitive = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
        };
    }

    public async Task<BridgeExecutionResult<TResponse>> RunJsonAsync<TResponse>(
        BridgeExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var effectiveTimeout = request.Timeout ?? _settings.DefaultTimeout;

        if (effectiveTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "The effective timeout must be greater than zero.");
        }

        var stopwatch = Stopwatch.StartNew();
        using var process = new Process
        {
            StartInfo = CreateStartInfo(request),
        };

        try
        {
            if (!process.Start())
            {
                var startFailedResult = BridgeExecutionResult<TResponse>.Failure(
                    BridgeExecutionFailureKind.StartFailed,
                    "The external process could not be started.",
                    string.Empty,
                    string.Empty,
                    null,
                    stopwatch.Elapsed);

                await LogFailureAsync(request, startFailedResult);
                return startFailedResult;
            }
        }
        catch (Exception exception)
        {
            var startExceptionResult = BridgeExecutionResult<TResponse>.Failure(
                BridgeExecutionFailureKind.StartFailed,
                $"Unable to start the external process: {exception.Message}",
                string.Empty,
                string.Empty,
                null,
                stopwatch.Elapsed);

            await LogFailureAsync(request, startExceptionResult);
            return startExceptionResult;
        }

        var standardOutputTask = process.StandardOutput.ReadToEndAsync();
        var standardErrorTask = process.StandardError.ReadToEndAsync();

        using var timeoutCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCancellationTokenSource.CancelAfter(effectiveTimeout);

        try
        {
            await process.WaitForExitAsync(timeoutCancellationTokenSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await KillProcessAsync(process);

            var timeoutStandardOutput = await standardOutputTask;
            var timeoutStandardError = await standardErrorTask;
            var timeoutResult = BridgeExecutionResult<TResponse>.Failure(
                BridgeExecutionFailureKind.Timeout,
                $"The external process exceeded the configured timeout of {effectiveTimeout.TotalSeconds:0.#} second(s).",
                timeoutStandardOutput,
                timeoutStandardError,
                process.HasExited ? process.ExitCode : null,
                stopwatch.Elapsed);

            await LogFailureAsync(request, timeoutResult);
            return timeoutResult;
        }
        catch (OperationCanceledException)
        {
            await KillProcessAsync(process);

            var cancelledStandardOutput = await standardOutputTask;
            var cancelledStandardError = await standardErrorTask;
            return BridgeExecutionResult<TResponse>.Failure(
                BridgeExecutionFailureKind.Cancelled,
                "The bridge execution was cancelled.",
                cancelledStandardOutput,
                cancelledStandardError,
                process.HasExited ? process.ExitCode : null,
                stopwatch.Elapsed);
        }

        var standardOutput = await standardOutputTask;
        var standardError = await standardErrorTask;
        var exitCode = process.ExitCode;

        if (exitCode != 0)
        {
            var processFailedResult = BridgeExecutionResult<TResponse>.Failure(
                BridgeExecutionFailureKind.ProcessFailed,
                $"The external process returned a non-zero exit code ({exitCode}).",
                standardOutput,
                standardError,
                exitCode,
                stopwatch.Elapsed);

            await LogFailureAsync(request, processFailedResult);
            return processFailedResult;
        }

        if (string.IsNullOrWhiteSpace(standardOutput))
        {
            var noOutputResult = BridgeExecutionResult<TResponse>.Failure(
                BridgeExecutionFailureKind.NoOutput,
                "The external process completed successfully but did not write the expected JSON payload to stdout.",
                standardOutput,
                standardError,
                exitCode,
                stopwatch.Elapsed);

            await LogFailureAsync(request, noOutputResult);
            return noOutputResult;
        }

        try
        {
            if (!LooksLikeJson(standardOutput))
            {
                var unexpectedStdoutResult = BridgeExecutionResult<TResponse>.Failure(
                    BridgeExecutionFailureKind.InvalidJson,
                    $"The external process did not write the expected JSON payload to stdout. Stdout starts with: {BuildPreview(standardOutput)}",
                    standardOutput,
                    standardError,
                    exitCode,
                    stopwatch.Elapsed);

                await LogFailureAsync(request, unexpectedStdoutResult);
                return unexpectedStdoutResult;
            }

            var payload = JsonSerializer.Deserialize<TResponse>(standardOutput, _jsonSerializerOptions);

            if (payload is null)
            {
                var nullPayloadResult = BridgeExecutionResult<TResponse>.Failure(
                    BridgeExecutionFailureKind.InvalidJson,
                    "The external process returned JSON, but it does not match the expected payload shape.",
                    standardOutput,
                    standardError,
                    exitCode,
                    stopwatch.Elapsed);

                await LogFailureAsync(request, nullPayloadResult);
                return nullPayloadResult;
            }

            return BridgeExecutionResult<TResponse>.Success(
                payload,
                standardOutput,
                standardError,
                exitCode,
                stopwatch.Elapsed);
        }
        catch (JsonException exception)
        {
            var invalidJsonResult = BridgeExecutionResult<TResponse>.Failure(
                BridgeExecutionFailureKind.InvalidJson,
                $"The external process did not return the expected JSON payload on stdout: {exception.Message}",
                standardOutput,
                standardError,
                exitCode,
                stopwatch.Elapsed);

            await LogFailureAsync(request, invalidJsonResult);
            return invalidJsonResult;
        }
        catch (Exception exception)
        {
            var unexpectedErrorResult = BridgeExecutionResult<TResponse>.Failure(
                BridgeExecutionFailureKind.UnexpectedError,
                $"An unexpected bridge error occurred: {exception.Message}",
                standardOutput,
                standardError,
                exitCode,
                stopwatch.Elapsed);

            await LogFailureAsync(request, unexpectedErrorResult);
            return unexpectedErrorResult;
        }
    }

    private static ProcessStartInfo CreateStartInfo(BridgeExecutionRequest request)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = request.ExecutablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var environmentVariable in request.EnvironmentVariables)
        {
            startInfo.Environment[environmentVariable.Key] = environmentVariable.Value;
        }

        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static async Task KillProcessAsync(Process process)
    {
        if (process.HasExited)
        {
            return;
        }

        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
    }

    private async Task LogFailureAsync<TResponse>(
        BridgeExecutionRequest request,
        BridgeExecutionResult<TResponse> result)
    {
        try
        {
            var logFilePath = _settings.GetResolvedLogFilePath();
            var logDirectoryPath = Path.GetDirectoryName(logFilePath);

            if (string.IsNullOrWhiteSpace(logDirectoryPath))
            {
                return;
            }

            Directory.CreateDirectory(logDirectoryPath);

            var logMessageBuilder = new StringBuilder();
            logMessageBuilder.AppendLine($"[{DateTimeOffset.UtcNow:O}] Bridge failure");
            logMessageBuilder.AppendLine($"FailureKind: {result.FailureKind}");
            logMessageBuilder.AppendLine($"FailureMessage: {result.FailureMessage}");
            logMessageBuilder.AppendLine($"ExecutablePath: {request.ExecutablePath}");
            logMessageBuilder.AppendLine($"Arguments: {string.Join(" ", request.Arguments)}");
            logMessageBuilder.AppendLine($"WorkingDirectory: {request.WorkingDirectory ?? "<none>"}");
            logMessageBuilder.AppendLine($"ExitCode: {(result.ExitCode.HasValue ? result.ExitCode.Value : "<none>")}");
            logMessageBuilder.AppendLine($"DurationMs: {result.Duration.TotalMilliseconds:0}");
            logMessageBuilder.AppendLine($"Stdout: {Sanitize(result.StandardOutput)}");
            logMessageBuilder.AppendLine($"Stderr: {Sanitize(result.StandardError)}");
            logMessageBuilder.AppendLine();

            await File.AppendAllTextAsync(logFilePath, logMessageBuilder.ToString(), CancellationToken.None);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Unable to persist WaptBridge failure log: {exception.Message}");
        }
    }

    private static string Sanitize(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "<empty>"
            : value.Replace(Environment.NewLine, " ").Trim();
    }

    private static bool LooksLikeJson(string value)
    {
        var trimmedValue = value.AsSpan().TrimStart();
        return !trimmedValue.IsEmpty && (trimmedValue[0] == '{' || trimmedValue[0] == '[');
    }

    private static string BuildPreview(string value)
    {
        var sanitizedValue = Sanitize(value);
        return sanitizedValue.Length <= 160
            ? sanitizedValue
            : sanitizedValue[..160] + "...";
    }
}