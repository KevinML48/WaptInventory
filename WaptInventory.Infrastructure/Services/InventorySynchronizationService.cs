using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Models;
using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Infrastructure.Data;

namespace WaptInventory.Infrastructure.Services;

public sealed class InventorySynchronizationService : IInventorySynchronizationService
{
    private const int SampleHostLimit = 10;
    private const int SampleMaxWorkers = 2;
    private const string SampleBridgeArguments = "--host-limit 10 --max-workers 2 --recent-first";
    private const string SampleSummaryPrefix = "Echantillon WAPT charge";
    private const string RunningStatus = "Running";
    private const string SuccessStatus = "Success";
    private const string WarningStatus = "Warning";
    private const string ErrorStatus = "Error";
    private const string CancelledStatus = "Cancelled";

    private readonly SqliteAppDbContextFactory _dbContextFactory;
    private readonly IApplicationSettingsService _applicationSettingsService;
    private readonly IWaptBridgeExecutionService _bridgeExecutionService;

    public InventorySynchronizationService(
        SqliteAppDbContextFactory dbContextFactory,
        IApplicationSettingsService applicationSettingsService,
        IWaptBridgeExecutionService bridgeExecutionService)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
        _applicationSettingsService = applicationSettingsService ?? throw new ArgumentNullException(nameof(applicationSettingsService));
        _bridgeExecutionService = bridgeExecutionService ?? throw new ArgumentNullException(nameof(bridgeExecutionService));
    }

    public async Task<InventorySynchronizationResult> SynchronizeAsync(
        IProgress<InventorySynchronizationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await SynchronizeAsync(SynchronizationMode.Complete, progress, cancellationToken);
    }

    public async Task<InventorySynchronizationResult> SynchronizeSampleAsync(
        IProgress<InventorySynchronizationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await SynchronizeAsync(SynchronizationMode.Sample, progress, cancellationToken);
    }

    private async Task<InventorySynchronizationResult> SynchronizeAsync(
        SynchronizationMode synchronizationMode,
        IProgress<InventorySynchronizationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var startedAtUtc = DateTimeOffset.UtcNow;
        ReportProgress(progress, 5, synchronizationMode == SynchronizationMode.Sample
            ? "Initialisation de l'echantillon WAPT..."
            : "Initialisation de la lecture WAPT...");
        var syncHistoryId = await CreateSyncHistoryAsync(startedAtUtc, cancellationToken);

        try
        {
            WaptApplicationSettings runtimeSettings;

            try
            {
                ReportProgress(progress, 10, synchronizationMode == SynchronizationMode.Sample
                    ? "Chargement de la connexion pour l'echantillon WAPT..."
                    : "Chargement de la connexion WAPT...");
                runtimeSettings = await GetValidatedRuntimeSettingsAsync(synchronizationMode, cancellationToken);
            }
            catch (Exception exception)
            {
                var configurationDiagnostic = WaptBridgeUserDiagnosticMessageBuilder.BuildConfigurationIssueMessage(exception);
                var configurationMessage = synchronizationMode == SynchronizationMode.Sample
                    ? $"Chargement de l'echantillon WAPT impossible. {configurationDiagnostic}"
                    : $"Lecture WAPT impossible. {configurationDiagnostic}";
                await CompleteSyncHistoryAsync(syncHistoryId, ErrorStatus, 0, 0, configurationDiagnostic, cancellationToken);
                await LogFailureAsync(configurationMessage, syncHistoryId, exception.ToString(), string.Empty, string.Empty, null);

                return InventorySynchronizationResult.Create(
                    syncHistoryId,
                    InventorySynchronizationState.Failed,
                    configurationMessage,
                    startedAtUtc,
                    DateTimeOffset.UtcNow,
                    0,
                    0);
            }

            ReportProgress(progress, 20, synchronizationMode == SynchronizationMode.Sample
                ? "Chargement de l'echantillon WAPT via le bridge..."
                : "Lecture du serveur WAPT via le bridge...");
            var bridgeResult = await _bridgeExecutionService.RunJsonAsync<WaptInventorySnapshot>(
                runtimeSettings,
                synchronizationMode == SynchronizationMode.Sample ? "le chargement de l'echantillon WAPT" : "la synchronisation WAPT",
                cancellationToken);

            if (!bridgeResult.IsSuccess || bridgeResult.Payload is null)
            {
                var bridgeFailureDiagnostic = BuildBridgeFailureMessage(bridgeResult);
                var historyStatus = bridgeResult.FailureKind == BridgeExecutionFailureKind.Cancelled
                    ? CancelledStatus
                    : ErrorStatus;
                var bridgeFailureMessage = bridgeResult.FailureKind == BridgeExecutionFailureKind.Cancelled
                    ? (synchronizationMode == SynchronizationMode.Sample
                        ? "Chargement de l'echantillon WAPT annule pendant l'execution du bridge."
                        : "Lecture WAPT annulee pendant l'execution du bridge.")
                    : (synchronizationMode == SynchronizationMode.Sample
                        ? $"Chargement de l'echantillon WAPT impossible. {bridgeFailureDiagnostic}"
                        : $"Lecture WAPT impossible. {bridgeFailureDiagnostic}");

                await CompleteSyncHistoryAsync(syncHistoryId, historyStatus, 0, 0, bridgeFailureDiagnostic, cancellationToken);

                if (bridgeResult.FailureKind != BridgeExecutionFailureKind.Cancelled)
                {
                    await LogFailureAsync(
                        bridgeFailureMessage,
                        syncHistoryId,
                        null,
                        bridgeResult.StandardOutput,
                        bridgeResult.StandardError,
                        bridgeResult.ExitCode);
                }

                return InventorySynchronizationResult.Create(
                    syncHistoryId,
                    bridgeResult.FailureKind == BridgeExecutionFailureKind.Cancelled
                        ? InventorySynchronizationState.Cancelled
                        : InventorySynchronizationState.Failed,
                    bridgeFailureMessage,
                    startedAtUtc,
                    DateTimeOffset.UtcNow,
                    0,
                    0);
            }


            var bridgeWarnings = ExtractBridgeWarnings(bridgeResult.StandardError);
            if (bridgeWarnings.Count > 0)
            {
                await LogBridgeWarningsAsync(syncHistoryId, bridgeWarnings);
            }

            return await ApplySnapshotAsync(syncHistoryId, startedAtUtc, bridgeResult.Payload, bridgeWarnings, synchronizationMode, progress, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            var cancelledMessage = synchronizationMode == SynchronizationMode.Sample
                ? "Chargement de l'echantillon WAPT annule."
                : "Lecture WAPT annulee.";
            await CompleteSyncHistoryAsync(syncHistoryId, CancelledStatus, 0, 0, cancelledMessage, CancellationToken.None);

            return InventorySynchronizationResult.Create(
                syncHistoryId,
                InventorySynchronizationState.Cancelled,
                cancelledMessage,
                startedAtUtc,
                DateTimeOffset.UtcNow,
                0,
                0);
        }
        catch (Exception exception)
        {
            var failureDiagnostic = synchronizationMode == SynchronizationMode.Sample
                ? "Le chargement de l'echantillon WAPT a rencontre une erreur interne. Consultez les logs de synchronisation si le probleme persiste."
                : "La lecture WAPT a rencontre une erreur interne. Consultez les logs de synchronisation si le probleme persiste.";
            var failureMessage = synchronizationMode == SynchronizationMode.Sample
                ? $"Chargement de l'echantillon WAPT impossible. {failureDiagnostic}"
                : $"Lecture WAPT impossible. {failureDiagnostic}";
            await CompleteSyncHistoryAsync(syncHistoryId, ErrorStatus, 0, 0, failureDiagnostic, CancellationToken.None);
            await LogFailureAsync(failureMessage, syncHistoryId, exception.ToString(), string.Empty, string.Empty, null);

            return InventorySynchronizationResult.Create(
                syncHistoryId,
                InventorySynchronizationState.Failed,
                failureMessage,
                startedAtUtc,
                DateTimeOffset.UtcNow,
                0,
                0);
        }
    }

    private async Task<InventorySynchronizationResult> ApplySnapshotAsync(
        Guid syncHistoryId,
        DateTimeOffset startedAtUtc,
        WaptInventorySnapshot snapshot,
        IReadOnlyList<string> bridgeWarnings,
        SynchronizationMode synchronizationMode,
        IProgress<InventorySynchronizationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, 35, synchronizationMode == SynchronizationMode.Sample
            ? "Validation et normalisation de l'echantillon WAPT..."
            : "Validation et normalisation des donnees lues depuis WAPT...");
        var validationResult = ValidateAndNormalizeSnapshot(snapshot, startedAtUtc);

        foreach (var bridgeWarning in bridgeWarnings)
        {
            validationResult.AddAnomaly($"Bridge: {bridgeWarning}");
        }

        ReportProgress(progress, 45, synchronizationMode == SynchronizationMode.Sample
            ? "Mise a jour du cache local SQLite avec l'echantillon..."
            : "Mise a jour du cache local SQLite...");

        await using var dbContext = _dbContextFactory.CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var syncHistory = await dbContext.SyncHistories.SingleAsync(history => history.Id == syncHistoryId, cancellationToken);
            var existingMachines = await dbContext.Machines
                .Include(machine => machine.MachinePackages)
                .ToListAsync(cancellationToken);
            var existingPackages = await dbContext.Packages
                .Include(package => package.MachinePackages)
                .ToListAsync(cancellationToken);

            var machinesByWaptHostId = existingMachines
                .Where(machine => !string.IsNullOrWhiteSpace(machine.WaptHostId))
                .ToDictionary(machine => machine.WaptHostId!, StringComparer.OrdinalIgnoreCase);
            var machinesByHostname = existingMachines
                .ToDictionary(machine => machine.Hostname, StringComparer.OrdinalIgnoreCase);
            var packagesByIdentifier = existingPackages
                .ToDictionary(package => package.Identifier, StringComparer.OrdinalIgnoreCase);

            var processedMachineCount = 0;
            var retainedMachineIds = new HashSet<Guid>();

            foreach (var normalizedMachine in validationResult.Machines)
            {
                var machine = ResolveMachine(dbContext, normalizedMachine, machinesByWaptHostId, machinesByHostname);
                UpdateMachine(machine, normalizedMachine);
                retainedMachineIds.Add(machine.Id);

                var desiredPackages = new Dictionary<Guid, NormalizedPackageSnapshot>();

                foreach (var normalizedPackage in normalizedMachine.Packages.Values)
                {
                    var package = ResolvePackage(dbContext, normalizedPackage, packagesByIdentifier);
                    UpdatePackage(package, normalizedPackage);

                    desiredPackages[package.Id] = normalizedPackage;
                }

                ApplyMachinePackages(dbContext, machine, desiredPackages);
                processedMachineCount++;

                if (validationResult.ImportedMachineCount > 0)
                {
                    var percentage = 45 + (int)Math.Round((double)processedMachineCount / validationResult.ImportedMachineCount * 45);
                    ReportProgress(progress, percentage, $"Mise a jour du cache local des machines ({processedMachineCount}/{validationResult.ImportedMachineCount})...");
                }
            }

            if (synchronizationMode == SynchronizationMode.Sample)
            {
                PruneInventoryToSnapshot(dbContext, existingMachines, existingPackages, retainedMachineIds);
            }

            var completedAtUtc = DateTimeOffset.UtcNow;
            var finalState = validationResult.HasAnomalies
                ? InventorySynchronizationState.Warning
                : InventorySynchronizationState.Success;
            var finalStatus = validationResult.HasAnomalies ? WarningStatus : SuccessStatus;
            var finalMessage = BuildSuccessMessage(synchronizationMode, finalState, validationResult);
            var validationSummaryMessage = BuildValidationSummaryMessage(synchronizationMode, finalState, validationResult, finalMessage);

            if (validationResult.HasAnomalies)
            {
                await LogValidationAnomaliesAsync(syncHistoryId, validationResult);
            }

            syncHistory.Status = finalStatus;
            syncHistory.CompletedAtUtc = completedAtUtc;
            syncHistory.MachinesProcessedCount = validationResult.ImportedMachineCount;
            syncHistory.PackagesProcessedCount = validationResult.ImportedPackageCount;
            syncHistory.IgnoredElementsCount = validationResult.IgnoredElementsCount;
            syncHistory.AnomaliesCount = validationResult.AnomalyCount;
            syncHistory.ErrorMessage = validationSummaryMessage;

            ReportProgress(progress, 95, synchronizationMode == SynchronizationMode.Sample
                ? "Finalisation du chargement de l'echantillon WAPT et du cache local..."
                : "Finalisation de la lecture WAPT et du cache local...");
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            ReportProgress(progress, 100, finalMessage);

            return InventorySynchronizationResult.Create(
                syncHistoryId,
                finalState,
                finalMessage,
                startedAtUtc,
                completedAtUtc,
                validationResult.ImportedMachineCount,
                validationResult.ImportedPackageCount,
                validationResult.IgnoredMachinesCount,
                validationResult.IgnoredPackagesCount,
                validationResult.AnomalyCount);
        }
        catch (Exception exception)
        {
            await transaction.RollbackAsync(CancellationToken.None);

            const string failureDiagnostic = "La mise a jour du cache local a echoue. Consultez les logs de synchronisation pour le detail technique.";
            var failureMessage = $"Lecture WAPT impossible. {failureDiagnostic}";
            await CompleteSyncHistoryAsync(syncHistoryId, ErrorStatus, 0, 0, failureDiagnostic, CancellationToken.None);
            await LogFailureAsync(failureMessage, syncHistoryId, exception.ToString(), string.Empty, string.Empty, null);

            return InventorySynchronizationResult.Create(
                syncHistoryId,
                InventorySynchronizationState.Failed,
                failureMessage,
                startedAtUtc,
                DateTimeOffset.UtcNow,
                0,
                0);
        }
    }

    private async Task<WaptApplicationSettings> GetValidatedRuntimeSettingsAsync(
        SynchronizationMode synchronizationMode,
        CancellationToken cancellationToken)
    {
        var storedSettings = await _applicationSettingsService.GetWaptApplicationSettingsAsync(cancellationToken);
        var runtimeSettings = PrepareRuntimeSettingsForSynchronizationMode(
            WaptInstalledConfigurationResolver.ResolveEffectiveSettings(storedSettings),
            synchronizationMode);

        await LogRuntimeSettingsResolutionAsync(storedSettings, runtimeSettings);

        WaptApplicationSettingsValidator.Validate(runtimeSettings);
        return runtimeSettings;
    }

    private static WaptApplicationSettings PrepareRuntimeSettingsForSynchronizationMode(
        WaptApplicationSettings runtimeSettings,
        SynchronizationMode synchronizationMode)
    {
        if (synchronizationMode != SynchronizationMode.Sample)
        {
            return runtimeSettings;
        }

        return new WaptApplicationSettings
        {
            AuthenticationMode = runtimeSettings.AuthenticationMode,
            BridgeExecutablePath = runtimeSettings.BridgeExecutablePath,
            BridgeScriptPath = runtimeSettings.BridgeScriptPath,
            PythonExecutablePath = runtimeSettings.PythonExecutablePath,
            ClientPkcs12Path = runtimeSettings.ClientPkcs12Path,
            ClientPkcs12Password = runtimeSettings.ClientPkcs12Password,
            ClientCertificatePath = runtimeSettings.ClientCertificatePath,
            ClientPrivateKeyPath = runtimeSettings.ClientPrivateKeyPath,
            ServerCertificateAuthorityPath = runtimeSettings.ServerCertificateAuthorityPath,
            VerifySsl = runtimeSettings.VerifySsl,
            WaptServerUrl = runtimeSettings.WaptServerUrl,
            ConnectionProfileName = runtimeSettings.ConnectionProfileName,
            UserName = runtimeSettings.UserName,
            ConnectionPassword = runtimeSettings.ConnectionPassword,
            BridgeArguments = CombineBridgeArguments(runtimeSettings.BridgeArguments, SampleBridgeArguments),
            WorkingDirectory = runtimeSettings.WorkingDirectory,
            TimeoutSeconds = runtimeSettings.TimeoutSeconds,
        };
    }

    private static WaptBridgeCommandSettings CreateBridgeCommandSettings(WaptApplicationSettings runtimeSettings)
    {
        return new WaptBridgeCommandSettings
        {
            ExecutablePath = runtimeSettings.BridgeExecutablePath,
            PythonExecutablePath = string.IsNullOrWhiteSpace(runtimeSettings.PythonExecutablePath)
                ? "python.exe"
                : runtimeSettings.PythonExecutablePath,
            ScriptPath = runtimeSettings.BridgeScriptPath,
            Arguments = ParseBridgeArguments(runtimeSettings.BridgeArguments),
            WorkingDirectory = string.IsNullOrWhiteSpace(runtimeSettings.WorkingDirectory)
                ? null
                : runtimeSettings.WorkingDirectory,
            Timeout = TimeSpan.FromSeconds(runtimeSettings.TimeoutSeconds > 0 ? runtimeSettings.TimeoutSeconds : 90),
        };
    }

    private static IReadOnlyDictionary<string, string> CreateBridgeEnvironmentVariables(WaptApplicationSettings runtimeSettings)
    {
        var environmentVariables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(runtimeSettings.WaptServerUrl))
        {
            environmentVariables["WAPTINVENTORY_WAPT_SERVER_URL"] = runtimeSettings.WaptServerUrl;
        }

        if (!string.IsNullOrWhiteSpace(runtimeSettings.UserName))
        {
            environmentVariables["WAPTINVENTORY_WAPT_USERNAME"] = runtimeSettings.UserName;
        }

        environmentVariables["WAPTINVENTORY_WAPT_TIMEOUT_SECONDS"] =
            (runtimeSettings.TimeoutSeconds > 0 ? runtimeSettings.TimeoutSeconds : 90).ToString();

        return environmentVariables;
    }

    private static SnapshotValidationResult ValidateAndNormalizeSnapshot(
        WaptInventorySnapshot snapshot,
        DateTimeOffset startedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var validationResult = new SnapshotValidationResult
        {
            SnapshotTimestamp = ResolveSnapshotTimestamp(snapshot, startedAtUtc),
        };

        ValidateSnapshotContract(snapshot, validationResult);

        if (snapshot.Machines is null)
        {
            validationResult.AddAnomaly("Le snapshot du bridge contient une liste de machines nulle. Aucune machine n'a ete importee.");
            return validationResult;
        }

        var machinesByKey = new Dictionary<string, NormalizedMachineSnapshot>(StringComparer.OrdinalIgnoreCase);

        foreach (var machine in snapshot.Machines)
        {
            ValidateAndNormalizeMachine(machine, machinesByKey, validationResult);
        }

        validationResult.Machines.AddRange(machinesByKey.Values);
        return validationResult;
    }

    private static DateTimeOffset ResolveSnapshotTimestamp(
        WaptInventorySnapshot snapshot,
        DateTimeOffset startedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return snapshot.GeneratedAtUtc ?? startedAtUtc;
    }

    private static void ValidateSnapshotContract(WaptInventorySnapshot snapshot, SnapshotValidationResult validationResult)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(validationResult);

        if (snapshot.GeneratedAtUtc is null)
        {
            validationResult.AddAnomaly("Le snapshot du bridge ne contient pas generatedAtUtc ou sa valeur est invalide. La date de demarrage de la synchronisation est utilisee en secours.");
        }

        if (string.IsNullOrWhiteSpace(snapshot.ContractVersion))
        {
            validationResult.AddAnomaly("Le snapshot du bridge ne contient pas contractVersion. Le contrat 1.0 est suppose.");
            return;
        }

        if (!string.Equals(snapshot.ContractVersion.Trim(), WaptInventorySnapshot.CurrentContractVersion, StringComparison.Ordinal))
        {
            validationResult.AddAnomaly($"Le snapshot du bridge annonce contractVersion='{snapshot.ContractVersion}'. La synchronisation continue en mode tolerant.");
        }
    }

    private static void ValidateAndNormalizeMachine(
        WaptMachineSnapshot? machine,
        IDictionary<string, NormalizedMachineSnapshot> machinesByKey,
        SnapshotValidationResult validationResult)
    {
        if (machine is null)
        {
            validationResult.IgnoreMachine("Une entree machine nulle a ete ignoree.");
            return;
        }

        var fullyQualifiedDomainName = NormalizeText(machine.FullyQualifiedDomainName);
        var hostname = ResolveMachineHostname(machine.Hostname, fullyQualifiedDomainName);

        if (string.IsNullOrWhiteSpace(hostname))
        {
            validationResult.IgnoreMachine("Une machine a ete ignoree car son nom est vide et aucun nom exploitable n'a pu etre derive.");
            return;
        }

        var machineKey = BuildMachineKey(machine.WaptHostId, fullyQualifiedDomainName, hostname);

        if (!machinesByKey.TryGetValue(machineKey, out var normalizedMachine))
        {
            normalizedMachine = new NormalizedMachineSnapshot
            {
                Hostname = hostname,
                FullyQualifiedDomainName = fullyQualifiedDomainName,
                WaptHostId = NormalizeText(machine.WaptHostId),
                OperatingSystem = NormalizeText(machine.OperatingSystem),
                IpAddress = NormalizeText(machine.IpAddress),
                LastContactAtUtc = machine.LastContactAtUtc,
            };

            machinesByKey.Add(machineKey, normalizedMachine);
        }
        else
        {
            validationResult.IgnoreMachine($"Machine '{hostname}': un doublon a ete detecte et fusionne avec l'entree existante.");
            MergeMachine(
                normalizedMachine,
                hostname,
                fullyQualifiedDomainName,
                NormalizeText(machine.WaptHostId),
                NormalizeText(machine.OperatingSystem),
                NormalizeText(machine.IpAddress),
                machine.LastContactAtUtc);
        }

        if (machine.Packages is null)
        {
            validationResult.AddAnomaly($"Machine '{normalizedMachine.Hostname}': la liste des packages est nulle. Elle est traitee comme vide.");
            return;
        }

        ValidateAndNormalizePackages(machine.Packages, normalizedMachine, validationResult);
    }

    private static void ValidateAndNormalizePackages(
        IReadOnlyList<WaptPackageSnapshot> packages,
        NormalizedMachineSnapshot machine,
        SnapshotValidationResult validationResult)
    {
        foreach (var package in packages)
        {
            if (package is null)
            {
                validationResult.IgnorePackage($"Machine '{machine.Hostname}': une entree package nulle a ete ignoree.");
                continue;
            }

            var identifier = NormalizeText(package.Identifier);
            if (string.IsNullOrWhiteSpace(identifier))
            {
                validationResult.IgnorePackage($"Machine '{machine.Hostname}': un package a ete ignore car son nom est vide.");
                continue;
            }

            var installedVersion = NormalizeText(package.InstalledVersion);
            if (string.IsNullOrWhiteSpace(installedVersion))
            {
                validationResult.IgnorePackage($"Machine '{machine.Hostname}': le package '{identifier}' a ete ignore car la version est absente.");
                continue;
            }

            var lastReportedAtUtc = ResolvePackageTimestamp(
                package.LastReportedAtUtc,
                machine.LastContactAtUtc,
                validationResult.SnapshotTimestamp,
                validationResult,
                machine.Hostname,
                identifier);

            if (!machine.Packages.TryGetValue(identifier, out var normalizedPackage))
            {
                machine.Packages.Add(identifier, new NormalizedPackageSnapshot
                {
                    Identifier = identifier,
                    DisplayName = NormalizeText(package.DisplayName),
                    RepositoryVersion = NormalizeText(package.RepositoryVersion),
                    Description = NormalizeText(package.Description),
                    InstalledVersion = installedVersion,
                    LastReportedAtUtc = lastReportedAtUtc,
                });

                continue;
            }

            validationResult.IgnorePackage($"Machine '{machine.Hostname}': le package '{identifier}' a ete ignore comme doublon. La ligne la plus recente est conservee.");
            MergePackage(
                normalizedPackage,
                NormalizeText(package.DisplayName),
                NormalizeText(package.RepositoryVersion),
                NormalizeText(package.Description),
                installedVersion,
                lastReportedAtUtc);
        }
    }

    private static void MergeMachine(
        NormalizedMachineSnapshot target,
        string hostname,
        string? fullyQualifiedDomainName,
        string? waptHostId,
        string? operatingSystem,
        string? ipAddress,
        DateTimeOffset? lastContactAtUtc)
    {
        target.Hostname = string.IsNullOrWhiteSpace(target.Hostname) ? hostname : target.Hostname;
        target.FullyQualifiedDomainName ??= fullyQualifiedDomainName;
        target.WaptHostId ??= waptHostId;
        target.OperatingSystem ??= operatingSystem;
        target.IpAddress ??= ipAddress;
        target.LastContactAtUtc = Max(target.LastContactAtUtc, lastContactAtUtc);
    }

    private static void MergePackage(
        NormalizedPackageSnapshot target,
        string? displayName,
        string? repositoryVersion,
        string? description,
        string installedVersion,
        DateTimeOffset lastReportedAtUtc)
    {
        if (lastReportedAtUtc >= target.LastReportedAtUtc)
        {
            target.DisplayName = displayName ?? target.DisplayName;
            target.RepositoryVersion = repositoryVersion ?? target.RepositoryVersion;
            target.Description = description ?? target.Description;
            target.InstalledVersion = installedVersion;
            target.LastReportedAtUtc = lastReportedAtUtc;
            return;
        }

        target.DisplayName ??= displayName;
        target.RepositoryVersion ??= repositoryVersion;
        target.Description ??= description;
    }

    private static DateTimeOffset ResolvePackageTimestamp(
        DateTimeOffset? packageTimestamp,
        DateTimeOffset? machineTimestamp,
        DateTimeOffset snapshotTimestamp,
        SnapshotValidationResult validationResult,
        string hostname,
        string packageIdentifier)
    {
        if (packageTimestamp is not null)
        {
            return packageTimestamp.Value;
        }

        validationResult.AddAnomaly($"Machine '{hostname}': le package '{packageIdentifier}' ne contient pas de date exploitable. Une date de secours est utilisee.");
        return machineTimestamp ?? snapshotTimestamp;
    }

    private static string BuildMachineKey(string? waptHostId, string? fullyQualifiedDomainName, string hostname)
    {
        var normalizedWaptHostId = NormalizeText(waptHostId);
        if (!string.IsNullOrWhiteSpace(normalizedWaptHostId))
        {
            return $"id:{normalizedWaptHostId}";
        }

        var normalizedFullyQualifiedDomainName = NormalizeText(fullyQualifiedDomainName);
        if (!string.IsNullOrWhiteSpace(normalizedFullyQualifiedDomainName))
        {
            return $"fqdn:{normalizedFullyQualifiedDomainName}";
        }

        return $"host:{hostname}";
    }

    private static string? ResolveMachineHostname(string? hostname, string? fullyQualifiedDomainName)
    {
        var normalizedHostname = NormalizeText(hostname);
        if (!string.IsNullOrWhiteSpace(normalizedHostname))
        {
            return normalizedHostname;
        }

        return DeriveHostnameFromFullyQualifiedDomainName(fullyQualifiedDomainName);
    }

    private static string? DeriveHostnameFromFullyQualifiedDomainName(string? fullyQualifiedDomainName)
    {
        var normalizedFullyQualifiedDomainName = NormalizeText(fullyQualifiedDomainName);
        if (string.IsNullOrWhiteSpace(normalizedFullyQualifiedDomainName))
        {
            return null;
        }

        var separatorIndex = normalizedFullyQualifiedDomainName.IndexOf('.');
        return separatorIndex <= 0
            ? normalizedFullyQualifiedDomainName
            : normalizedFullyQualifiedDomainName[..separatorIndex];
    }

    private static string? NormalizeText(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private static Machine ResolveMachine(
        AppDbContext dbContext,
        NormalizedMachineSnapshot normalizedMachine,
        IDictionary<string, Machine> machinesByWaptHostId,
        IDictionary<string, Machine> machinesByHostname)
    {
        Machine? machine = null;

        if (!string.IsNullOrWhiteSpace(normalizedMachine.WaptHostId)
            && machinesByWaptHostId.TryGetValue(normalizedMachine.WaptHostId, out var machineByWaptHostId))
        {
            machine = machineByWaptHostId;
        }
        else if (machinesByHostname.TryGetValue(normalizedMachine.Hostname, out var machineByHostname))
        {
            machine = machineByHostname;
        }

        if (machine is not null)
        {
            return machine;
        }

        machine = new Machine
        {
            Hostname = normalizedMachine.Hostname,
        };

        dbContext.Machines.Add(machine);
        machinesByHostname[machine.Hostname] = machine;

        if (!string.IsNullOrWhiteSpace(normalizedMachine.WaptHostId))
        {
            machinesByWaptHostId[normalizedMachine.WaptHostId] = machine;
        }

        return machine;
    }

    private static Package ResolvePackage(
        AppDbContext dbContext,
        NormalizedPackageSnapshot normalizedPackage,
        IDictionary<string, Package> packagesByIdentifier)
    {
        if (packagesByIdentifier.TryGetValue(normalizedPackage.Identifier, out var package))
        {
            return package;
        }

        package = new Package
        {
            Identifier = normalizedPackage.Identifier,
        };

        dbContext.Packages.Add(package);
        packagesByIdentifier[package.Identifier] = package;
        return package;
    }

    private static void UpdateMachine(Machine machine, NormalizedMachineSnapshot normalizedMachine)
    {
        machine.Hostname = normalizedMachine.Hostname;
        machine.FullyQualifiedDomainName = normalizedMachine.FullyQualifiedDomainName;
        machine.WaptHostId = normalizedMachine.WaptHostId;
        machine.OperatingSystem = normalizedMachine.OperatingSystem;
        machine.IpAddress = normalizedMachine.IpAddress;
        machine.LastSeenAtUtc = Max(machine.LastSeenAtUtc, normalizedMachine.LastContactAtUtc);
    }

    private static void UpdatePackage(Package package, NormalizedPackageSnapshot normalizedPackage)
    {
        package.DisplayName = string.IsNullOrWhiteSpace(normalizedPackage.DisplayName)
            ? package.DisplayName
            : normalizedPackage.DisplayName;
        package.RepositoryVersion = string.IsNullOrWhiteSpace(normalizedPackage.RepositoryVersion)
            ? package.RepositoryVersion
            : normalizedPackage.RepositoryVersion;
        package.Description = string.IsNullOrWhiteSpace(normalizedPackage.Description)
            ? package.Description
            : normalizedPackage.Description;
        package.LastSeenAtUtc = Max(package.LastSeenAtUtc, normalizedPackage.LastReportedAtUtc);
    }

    private static void ApplyMachinePackages(
        AppDbContext dbContext,
        Machine machine,
        IReadOnlyDictionary<Guid, NormalizedPackageSnapshot> desiredPackages)
    {
        var existingMachinePackages = machine.MachinePackages.ToDictionary(machinePackage => machinePackage.PackageId);

        foreach (var existingMachinePackage in existingMachinePackages.Values.Where(machinePackage => !desiredPackages.ContainsKey(machinePackage.PackageId)).ToList())
        {
            dbContext.MachinePackages.Remove(existingMachinePackage);
            machine.MachinePackages.Remove(existingMachinePackage);
        }

        foreach (var desiredPackage in desiredPackages)
        {
            if (existingMachinePackages.TryGetValue(desiredPackage.Key, out var existingMachinePackage))
            {
                existingMachinePackage.InstalledVersion = desiredPackage.Value.InstalledVersion;
                existingMachinePackage.LastReportedAtUtc = desiredPackage.Value.LastReportedAtUtc;
                continue;
            }

            machine.MachinePackages.Add(new MachinePackage
            {
                Machine = machine,
                PackageId = desiredPackage.Key,
                InstalledVersion = desiredPackage.Value.InstalledVersion,
                LastReportedAtUtc = desiredPackage.Value.LastReportedAtUtc,
            });
        }
    }

    private static void PruneInventoryToSnapshot(
        AppDbContext dbContext,
        IReadOnlyCollection<Machine> existingMachines,
        IReadOnlyCollection<Package> existingPackages,
        IReadOnlySet<Guid> retainedMachineIds)
    {
        var packagesById = existingPackages.ToDictionary(package => package.Id);

        foreach (var machine in existingMachines.Where(machine => !retainedMachineIds.Contains(machine.Id)).ToList())
        {
            foreach (var machinePackage in machine.MachinePackages.ToList())
            {
                dbContext.MachinePackages.Remove(machinePackage);
                machine.MachinePackages.Remove(machinePackage);

                if (packagesById.TryGetValue(machinePackage.PackageId, out var package))
                {
                    package.MachinePackages.Remove(machinePackage);
                }
            }

            dbContext.Machines.Remove(machine);
        }

        foreach (var package in existingPackages.Where(package => package.MachinePackages.Count == 0).ToList())
        {
            dbContext.Packages.Remove(package);
        }
    }

    private async Task<Guid> CreateSyncHistoryAsync(DateTimeOffset startedAtUtc, CancellationToken cancellationToken)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        var syncHistory = new SyncHistory
        {
            StartedAtUtc = startedAtUtc,
            Status = RunningStatus,
        };

        dbContext.SyncHistories.Add(syncHistory);
        await dbContext.SaveChangesAsync(cancellationToken);
        return syncHistory.Id;
    }

    private async Task CompleteSyncHistoryAsync(
        Guid syncHistoryId,
        string status,
        int machinesProcessedCount,
        int packagesProcessedCount,
        string? errorMessage,
        CancellationToken cancellationToken,
        int ignoredElementsCount = 0,
        int anomaliesCount = 0)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();
        var syncHistory = await dbContext.SyncHistories.SingleAsync(history => history.Id == syncHistoryId, cancellationToken);

        syncHistory.Status = status;
        syncHistory.CompletedAtUtc = DateTimeOffset.UtcNow;
        syncHistory.MachinesProcessedCount = machinesProcessedCount;
        syncHistory.PackagesProcessedCount = packagesProcessedCount;
        syncHistory.IgnoredElementsCount = ignoredElementsCount;
        syncHistory.AnomaliesCount = anomaliesCount;
        syncHistory.ErrorMessage = errorMessage;

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task LogFailureAsync(
        string message,
        Guid syncHistoryId,
        string? exceptionDetails,
        string standardOutput,
        string standardError,
        int? exitCode)
    {
        await AppendDiagnosticLogAsync(
            "Synchronization failure",
            [
                $"SyncHistoryId: {syncHistoryId}",
                $"Message: {message}",
                $"ExitCode: {(exitCode.HasValue ? exitCode.Value : "<none>")}",
                $"Exception: {exceptionDetails ?? "<none>"}",
                $"Stdout: {Sanitize(standardOutput)}",
                $"Stderr: {Sanitize(standardError)}",
            ]);
    }

    private async Task LogValidationAnomaliesAsync(Guid syncHistoryId, SnapshotValidationResult validationResult)
    {
        if (!validationResult.HasAnomalies)
        {
            return;
        }

        var lines = new List<string>
        {
            $"SyncHistoryId: {syncHistoryId}",
            $"ImportedMachines: {validationResult.ImportedMachineCount}",
            $"ImportedPackages: {validationResult.ImportedPackageCount}",
            $"IgnoredMachines: {validationResult.IgnoredMachinesCount}",
            $"IgnoredPackages: {validationResult.IgnoredPackagesCount}",
            $"Anomalies: {validationResult.AnomalyCount}",
        };

        lines.AddRange(validationResult.Anomalies.Select((anomaly, index) => $"Anomaly[{index + 1}]: {anomaly}"));

        await AppendDiagnosticLogAsync("Synchronization validation anomalies", lines);
    }

    private async Task LogBridgeWarningsAsync(Guid syncHistoryId, IReadOnlyList<string> bridgeWarnings)
    {
        if (bridgeWarnings.Count == 0)
        {
            return;
        }

        var lines = new List<string>
        {
            $"SyncHistoryId: {syncHistoryId}",
            $"BridgeWarnings: {bridgeWarnings.Count}",
        };

        lines.AddRange(bridgeWarnings.Select((warning, index) => $"BridgeWarning[{index + 1}]: {warning}"));
        await AppendDiagnosticLogAsync("Synchronization bridge warnings", lines);
    }

    private async Task LogRuntimeSettingsResolutionAsync(
        WaptApplicationSettings storedSettings,
        WaptApplicationSettings resolvedSettings)
    {
        await AppendDiagnosticLogAsync(
            "Synchronization runtime settings",
            [
                $"StoredAuthenticationMode: {WaptAuthenticationModeResolver.Resolve(storedSettings)}",
                $"StoredServerUrlPresent: {FormatPresence(storedSettings.WaptServerUrl)}",
                $"StoredServerCaPresent: {FormatPresence(storedSettings.ServerCertificateAuthorityPath)}",
                $"StoredUserNamePresent: {FormatPresence(storedSettings.UserName)}",
                $"StoredConnectionPasswordPresent: {FormatSecretPresence(storedSettings.ConnectionPassword)}",
                $"StoredPythonExecutablePath: {storedSettings.PythonExecutablePath ?? "<empty>"}",
                $"ResolvedAuthenticationMode: {WaptAuthenticationModeResolver.Resolve(resolvedSettings)}",
                $"ResolvedServerUrl: {resolvedSettings.WaptServerUrl ?? "<empty>"}",
                $"ResolvedServerCaPresent: {FormatPresence(resolvedSettings.ServerCertificateAuthorityPath)}",
                $"ResolvedUserNamePresent: {FormatPresence(resolvedSettings.UserName)}",
                $"ResolvedConnectionPasswordPresent: {FormatSecretPresence(resolvedSettings.ConnectionPassword)}",
                $"ResolvedPythonExecutablePath: {resolvedSettings.PythonExecutablePath ?? "<empty>"}",
                $"ResolvedBridgeScriptPath: {resolvedSettings.BridgeScriptPath ?? "<empty>"}",
                $"ResolvedLocalConfigPath: {WaptInstalledConfigurationResolver.ResolveLocalWaptConfigPath() ?? "<empty>"}",
                $"ResolvedLocalRuntimeDirectory: {WaptInstalledConfigurationResolver.ResolveLocalWaptRuntimeDirectory() ?? "<empty>"}",
            ]);
    }

    private async Task AppendDiagnosticLogAsync(string entryTitle, IEnumerable<string> lines)
    {
        try
        {
            var logFilePath = GetLogFilePath();
            var logDirectoryPath = Path.GetDirectoryName(logFilePath);

            if (string.IsNullOrWhiteSpace(logDirectoryPath))
            {
                return;
            }

            Directory.CreateDirectory(logDirectoryPath);

            var logBuilder = new StringBuilder();
            logBuilder.AppendLine($"[{DateTimeOffset.UtcNow:O}] {entryTitle}");

            foreach (var line in lines)
            {
                logBuilder.AppendLine(line);
            }

            logBuilder.AppendLine();

            await File.AppendAllTextAsync(logFilePath, logBuilder.ToString(), CancellationToken.None);
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Unable to persist synchronization diagnostics log: {exception.Message}");
        }
    }

    private static string BuildSuccessMessage(
        SynchronizationMode synchronizationMode,
        InventorySynchronizationState finalState,
        SnapshotValidationResult validationResult)
    {
        if (synchronizationMode == SynchronizationMode.Sample)
        {
            if (finalState != InventorySynchronizationState.Warning)
            {
                return $"{SampleSummaryPrefix} : {validationResult.ImportedMachineCount} machine(s), {validationResult.ImportedPackageCount} package(s) lu(s).";
            }

            return $"{SampleSummaryPrefix} avec avertissements : {validationResult.ImportedMachineCount} machine(s), {validationResult.ImportedPackageCount} package(s) lu(s), {validationResult.IgnoredElementsCount} element(s) ignore(s), {validationResult.AnomalyCount} anomalie(s).";
        }

        var summary = $"{validationResult.ImportedMachineCount} machine(s) lue(s) depuis WAPT, {validationResult.ImportedPackageCount} package(s) installe(s) lus, {validationResult.IgnoredElementsCount} element(s) ignore(s).";

        if (finalState != InventorySynchronizationState.Warning)
        {
            return $"Lecture WAPT terminee avec succes. Le cache local a ete mis a jour. {summary}";
        }

        return $"Lecture WAPT terminee avec avertissements. Le cache local a ete mis a jour avec les donnees valides. {summary} {validationResult.AnomalyCount} anomalie(s) rencontree(s).";
    }

    private static string? BuildValidationSummaryMessage(
        SynchronizationMode synchronizationMode,
        InventorySynchronizationState finalState,
        SnapshotValidationResult validationResult,
        string finalMessage)
    {
        if (synchronizationMode == SynchronizationMode.Sample)
        {
            return finalMessage;
        }

        if (!validationResult.HasAnomalies)
        {
            return null;
        }

        return WaptBridgeUserDiagnosticMessageBuilder.BuildWarningMessage(
            validationResult.IgnoredElementsCount,
            validationResult.AnomalyCount);
    }

    private static DateTimeOffset? Max(DateTimeOffset? left, DateTimeOffset? right)
    {
        if (left is null)
        {
            return right;
        }

        if (right is null)
        {
            return left;
        }

        return left >= right ? left : right;
    }

    private string GetLogFilePath()
    {
        return _applicationSettingsService.GetLocalStorageSettings().GetLogFilePath("inventory-sync.log");
    }

    private static string[] ParseBridgeArguments(string? bridgeArguments)
    {
        if (string.IsNullOrWhiteSpace(bridgeArguments))
        {
            return Array.Empty<string>();
        }

        var arguments = new List<string>();
        var currentArgument = new StringBuilder();
        var isInsideQuotes = false;

        foreach (var character in bridgeArguments)
        {
            if (character == '"')
            {
                isInsideQuotes = !isInsideQuotes;
                continue;
            }

            if (!isInsideQuotes && (char.IsWhiteSpace(character) || character == ';'))
            {
                AddArgument(arguments, currentArgument);
                continue;
            }

            currentArgument.Append(character);
        }

        if (isInsideQuotes)
        {
            throw new InvalidOperationException("Les arguments du bridge contiennent un guillemet non ferme.");
        }

        AddArgument(arguments, currentArgument);
        return arguments.ToArray();
    }

    private static string CombineBridgeArguments(string? existingArguments, string additionalArguments)
    {
        var normalizedExistingArguments = string.IsNullOrWhiteSpace(existingArguments) ? null : existingArguments.Trim();
        return string.IsNullOrWhiteSpace(normalizedExistingArguments)
            ? additionalArguments
            : $"{normalizedExistingArguments} {additionalArguments}";
    }

    private static string Sanitize(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "<empty>"
            : value.Replace(Environment.NewLine, " ").Trim();
    }

    private static IReadOnlyList<string> ExtractBridgeWarnings(string standardError)
    {
        if (string.IsNullOrWhiteSpace(standardError))
        {
            return Array.Empty<string>();
        }

        var warnings = new List<string>();

        foreach (var line in standardError.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmedLine = line.Trim();
            if (!trimmedLine.StartsWith("[warn]", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var warning = trimmedLine[6..].Trim();
            if (!string.IsNullOrWhiteSpace(warning))
            {
                warnings.Add(warning);
            }
        }

        return warnings;
    }

    private static string FormatPresence(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "no" : "yes";
    }

    private static string FormatSecretPresence(string? value)
    {
        return string.IsNullOrEmpty(value) ? "no" : "yes";
    }

    private static void ReportProgress(IProgress<InventorySynchronizationProgress>? progress, int percentage, string message)
    {
        progress?.Report(InventorySynchronizationProgress.Create(percentage, message));
    }

    private static string BuildBridgeFailureMessage(BridgeExecutionResult<WaptInventorySnapshot> bridgeResult)
    {
        return WaptBridgeUserDiagnosticMessageBuilder.BuildExecutionIssueMessage(
            bridgeResult.FailureKind,
            bridgeResult.FailureMessage,
            bridgeResult.StandardError);
    }

    private static void AddArgument(ICollection<string> arguments, StringBuilder currentArgument)
    {
        if (currentArgument.Length == 0)
        {
            return;
        }

        arguments.Add(currentArgument.ToString());
        currentArgument.Clear();
    }

    private enum SynchronizationMode
    {
        Complete,
        Sample,
    }

    private sealed class NormalizedMachineSnapshot
    {
        public string Hostname { get; set; } = string.Empty;

        public string? FullyQualifiedDomainName { get; set; }

        public string? WaptHostId { get; set; }

        public string? OperatingSystem { get; set; }

        public string? IpAddress { get; set; }

        public DateTimeOffset? LastContactAtUtc { get; set; }

        public Dictionary<string, NormalizedPackageSnapshot> Packages { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class NormalizedPackageSnapshot
    {
        public string Identifier { get; set; } = string.Empty;

        public string? DisplayName { get; set; }

        public string? RepositoryVersion { get; set; }

        public string? Description { get; set; }

        public string InstalledVersion { get; set; } = string.Empty;

        public DateTimeOffset LastReportedAtUtc { get; set; }
    }

    private sealed class SnapshotValidationResult
    {
        public DateTimeOffset SnapshotTimestamp { get; set; }

        public List<NormalizedMachineSnapshot> Machines { get; } = new();

        public List<string> Anomalies { get; } = new();

        public int IgnoredMachinesCount { get; private set; }

        public int IgnoredPackagesCount { get; private set; }

        public int ImportedMachineCount => Machines.Count;

        public int ImportedPackageCount => Machines.Sum(machine => machine.Packages.Count);

        public int IgnoredElementsCount => IgnoredMachinesCount + IgnoredPackagesCount;

        public int AnomalyCount => Anomalies.Count;

        public bool HasAnomalies => Anomalies.Count > 0;

        public void AddAnomaly(string message)
        {
            if (!string.IsNullOrWhiteSpace(message))
            {
                Anomalies.Add(message);
            }
        }

        public void IgnoreMachine(string message)
        {
            IgnoredMachinesCount++;
            AddAnomaly(message);
        }

        public void IgnorePackage(string message)
        {
            IgnoredPackagesCount++;
            AddAnomaly(message);
        }
    }
}