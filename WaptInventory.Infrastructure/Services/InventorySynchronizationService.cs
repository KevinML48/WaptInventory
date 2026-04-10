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
    private const string PackagePrefix = "cd48";
    private const int StandardMaxWorkers = 4;
    private const int SampleHostLimit = 10;
    private const int SampleMaxWorkers = 2;
    private const string StandardBridgeArguments = "--package-prefix cd48 --skip-repository-catalog --max-workers 4";
    private const string MachinesOnlyBridgeArguments = "--machines-only --skip-repository-catalog";
    private const string SampleBridgeArguments = "--host-limit 10 --max-workers 2 --recent-first --package-prefix cd48 --skip-repository-catalog";
    private const string MachinesOnlySummaryPrefix = "Machines WAPT chargees";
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
        return await SynchronizeAsync(SynchronizationMode.Standard, progress, cancellationToken);
    }

    public async Task<InventorySynchronizationResult> SynchronizeMachinesOnlyAsync(
        IProgress<InventorySynchronizationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await SynchronizeAsync(SynchronizationMode.MachinesOnly, progress, cancellationToken);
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
        ReportProgress(progress, 5, BuildInitializationProgressMessage(synchronizationMode));
        var syncHistoryId = await CreateSyncHistoryAsync(startedAtUtc, cancellationToken);

        try
        {
            WaptApplicationSettings runtimeSettings;

            try
            {
                ReportProgress(progress, 10, BuildConnectionProgressMessage(synchronizationMode));
                runtimeSettings = await GetValidatedRuntimeSettingsAsync(synchronizationMode, cancellationToken);
            }
            catch (Exception exception)
            {
                var configurationDiagnostic = WaptBridgeUserDiagnosticMessageBuilder.BuildConfigurationIssueMessage(exception);
                var configurationMessage = BuildConfigurationFailureMessage(synchronizationMode, configurationDiagnostic);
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

            ReportProgress(progress, 20, BuildBridgeProgressMessage(synchronizationMode));
            var bridgeResult = await _bridgeExecutionService.RunJsonAsync<WaptInventorySnapshot>(
                runtimeSettings,
                BuildBridgeOperationLabel(synchronizationMode),
                cancellationToken);

            if (!bridgeResult.IsSuccess || bridgeResult.Payload is null)
            {
                var bridgeFailureDiagnostic = BuildBridgeFailureMessage(bridgeResult);
                var historyStatus = bridgeResult.FailureKind == BridgeExecutionFailureKind.Cancelled
                    ? CancelledStatus
                    : ErrorStatus;
                var bridgeFailureMessage = bridgeResult.FailureKind == BridgeExecutionFailureKind.Cancelled
                    ? BuildBridgeCancellationMessage(synchronizationMode)
                    : BuildBridgeExecutionFailureMessage(synchronizationMode, bridgeFailureDiagnostic);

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
            var cancelledMessage = BuildCancellationMessage(synchronizationMode);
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
            var failureDiagnostic = BuildUnexpectedFailureDiagnostic(synchronizationMode);
            var failureMessage = BuildConfigurationFailureMessage(synchronizationMode, failureDiagnostic);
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
        ReportProgress(progress, 35, BuildValidationProgressMessage(synchronizationMode));
        var validationResult = ValidateAndNormalizeSnapshot(snapshot, startedAtUtc, synchronizationMode);

        foreach (var bridgeWarning in bridgeWarnings)
        {
            validationResult.AddAnomaly($"Bridge: {bridgeWarning}");
        }

        ReportProgress(progress, 45, BuildCacheUpdateProgressMessage(synchronizationMode));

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
            var machinesByFullyQualifiedDomainName = existingMachines
                .Where(machine => !string.IsNullOrWhiteSpace(machine.FullyQualifiedDomainName))
                .ToDictionary(machine => machine.FullyQualifiedDomainName!, StringComparer.OrdinalIgnoreCase);
            var machinesByHostname = existingMachines
                .ToDictionary(machine => machine.Hostname, StringComparer.OrdinalIgnoreCase);
            var packagesByIdentifier = existingPackages
                .ToDictionary(package => package.Identifier, StringComparer.OrdinalIgnoreCase);
            var packagesById = existingPackages.ToDictionary(package => package.Id);

            var processedMachineCount = 0;
            var retainedMachineIds = new HashSet<Guid>();

            foreach (var normalizedMachine in validationResult.Machines)
            {
                var machine = ResolveMachine(
                    dbContext,
                    normalizedMachine,
                    machinesByWaptHostId,
                    machinesByFullyQualifiedDomainName,
                    machinesByHostname);
                UpdateMachine(machine, normalizedMachine);
                RegisterMachineIndexes(machine, machinesByWaptHostId, machinesByFullyQualifiedDomainName, machinesByHostname);
                retainedMachineIds.Add(machine.Id);

                var desiredPackages = new Dictionary<Guid, NormalizedPackageSnapshot>();

                foreach (var normalizedPackage in normalizedMachine.Packages.Values)
                {
                    var package = ResolvePackage(dbContext, normalizedPackage, packagesByIdentifier, packagesById);
                    UpdatePackage(package, normalizedPackage);

                    desiredPackages[package.Id] = normalizedPackage;
                }

                ApplyMachinePackages(dbContext, machine, desiredPackages, packagesById);
                processedMachineCount++;

                if (validationResult.ImportedMachineCount > 0)
                {
                    var percentage = 45 + (int)Math.Round((double)processedMachineCount / validationResult.ImportedMachineCount * 45);
                    ReportProgress(progress, percentage, BuildMachineProgressMessage(synchronizationMode, processedMachineCount, validationResult.ImportedMachineCount));
                }
            }

            PruneInventoryToSnapshot(dbContext, existingMachines, existingPackages, retainedMachineIds);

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

            ReportProgress(progress, 95, BuildFinalizationProgressMessage(synchronizationMode));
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
        var additionalBridgeArguments = synchronizationMode switch
        {
            SynchronizationMode.Standard => StandardBridgeArguments,
            SynchronizationMode.MachinesOnly => MachinesOnlyBridgeArguments,
            SynchronizationMode.Sample => SampleBridgeArguments,
            _ => null,
        };

        if (string.IsNullOrWhiteSpace(additionalBridgeArguments))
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
            BridgeArguments = CombineBridgeArguments(runtimeSettings.BridgeArguments, additionalBridgeArguments),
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
        DateTimeOffset startedAtUtc,
        SynchronizationMode synchronizationMode)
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
            ValidateAndNormalizeMachine(machine, machinesByKey, validationResult, synchronizationMode);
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
        SnapshotValidationResult validationResult,
        SynchronizationMode synchronizationMode)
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
                Site = NormalizeText(machine.Site),
                OrganizationalUnit = NormalizeText(machine.OrganizationalUnit),
                DirectoryDistinguishedName = NormalizeText(machine.DirectoryDistinguishedName),
                Status = NormalizeText(machine.Status),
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
                NormalizeText(machine.Site),
                NormalizeText(machine.OrganizationalUnit),
                NormalizeText(machine.DirectoryDistinguishedName),
                NormalizeText(machine.Status),
                machine.LastContactAtUtc);
        }

        if (machine.Packages is null)
        {
            validationResult.AddAnomaly($"Machine '{normalizedMachine.Hostname}': la liste des packages est nulle. Elle est traitee comme vide.");
            return;
        }

        ValidateAndNormalizePackages(machine.Packages, normalizedMachine, validationResult, synchronizationMode);
    }

    private static void ValidateAndNormalizePackages(
        IReadOnlyList<WaptPackageSnapshot> packages,
        NormalizedMachineSnapshot machine,
        SnapshotValidationResult validationResult,
        SynchronizationMode synchronizationMode)
    {
        if (synchronizationMode == SynchronizationMode.MachinesOnly)
        {
            return;
        }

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

            if (RequiresPackageFiltering(synchronizationMode)
                && !identifier.StartsWith(PackagePrefix, StringComparison.OrdinalIgnoreCase))
            {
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
        string? site,
        string? organizationalUnit,
        string? directoryDistinguishedName,
        string? status,
        DateTimeOffset? lastContactAtUtc)
    {
        target.Hostname = string.IsNullOrWhiteSpace(target.Hostname) ? hostname : target.Hostname;
        target.FullyQualifiedDomainName ??= fullyQualifiedDomainName;
        target.WaptHostId ??= waptHostId;
        target.OperatingSystem ??= operatingSystem;
        target.IpAddress ??= ipAddress;
        target.Site ??= site;
        target.OrganizationalUnit ??= organizationalUnit;
        target.DirectoryDistinguishedName ??= directoryDistinguishedName;
        target.Status ??= status;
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
        IDictionary<string, Machine> machinesByFullyQualifiedDomainName,
        IDictionary<string, Machine> machinesByHostname)
    {
        Machine? machine = null;

        if (!string.IsNullOrWhiteSpace(normalizedMachine.WaptHostId)
            && machinesByWaptHostId.TryGetValue(normalizedMachine.WaptHostId, out var machineByWaptHostId))
        {
            machine = machineByWaptHostId;
        }
        else if (!string.IsNullOrWhiteSpace(normalizedMachine.FullyQualifiedDomainName)
            && machinesByFullyQualifiedDomainName.TryGetValue(normalizedMachine.FullyQualifiedDomainName, out var machineByFullyQualifiedDomainName))
        {
            machine = machineByFullyQualifiedDomainName;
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

    private static void RegisterMachineIndexes(
        Machine machine,
        IDictionary<string, Machine> machinesByWaptHostId,
        IDictionary<string, Machine> machinesByFullyQualifiedDomainName,
        IDictionary<string, Machine> machinesByHostname)
    {
        machinesByHostname[machine.Hostname] = machine;

        if (!string.IsNullOrWhiteSpace(machine.WaptHostId))
        {
            machinesByWaptHostId[machine.WaptHostId] = machine;
        }

        if (!string.IsNullOrWhiteSpace(machine.FullyQualifiedDomainName))
        {
            machinesByFullyQualifiedDomainName[machine.FullyQualifiedDomainName] = machine;
        }
    }

    private static Package ResolvePackage(
        AppDbContext dbContext,
        NormalizedPackageSnapshot normalizedPackage,
        IDictionary<string, Package> packagesByIdentifier,
        IDictionary<Guid, Package> packagesById)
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
        packagesById[package.Id] = package;
        return package;
    }

    private static void UpdateMachine(Machine machine, NormalizedMachineSnapshot normalizedMachine)
    {
        machine.Hostname = normalizedMachine.Hostname;
        machine.FullyQualifiedDomainName = normalizedMachine.FullyQualifiedDomainName;
        machine.WaptHostId = normalizedMachine.WaptHostId;
        machine.OperatingSystem = normalizedMachine.OperatingSystem;
        machine.IpAddress = normalizedMachine.IpAddress;
        machine.Site = normalizedMachine.Site;
        machine.OrganizationalUnit = normalizedMachine.OrganizationalUnit;
        machine.DirectoryDistinguishedName = normalizedMachine.DirectoryDistinguishedName;
        machine.Status = normalizedMachine.Status;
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
        IReadOnlyDictionary<Guid, NormalizedPackageSnapshot> desiredPackages,
        IReadOnlyDictionary<Guid, Package> packagesById)
    {
        var existingMachinePackages = machine.MachinePackages.ToDictionary(machinePackage => machinePackage.PackageId);

        foreach (var existingMachinePackage in existingMachinePackages.Values.Where(machinePackage => !desiredPackages.ContainsKey(machinePackage.PackageId)).ToList())
        {
            dbContext.MachinePackages.Remove(existingMachinePackage);
            machine.MachinePackages.Remove(existingMachinePackage);

            if (packagesById.TryGetValue(existingMachinePackage.PackageId, out var existingPackage))
            {
                existingPackage.MachinePackages.Remove(existingMachinePackage);
            }
        }

        foreach (var desiredPackage in desiredPackages)
        {
            if (existingMachinePackages.TryGetValue(desiredPackage.Key, out var existingMachinePackage))
            {
                existingMachinePackage.InstalledVersion = desiredPackage.Value.InstalledVersion;
                existingMachinePackage.LastReportedAtUtc = desiredPackage.Value.LastReportedAtUtc;
                continue;
            }

            var machinePackage = new MachinePackage
            {
                Machine = machine,
                PackageId = desiredPackage.Key,
                InstalledVersion = desiredPackage.Value.InstalledVersion,
                LastReportedAtUtc = desiredPackage.Value.LastReportedAtUtc,
            };

            if (packagesById.TryGetValue(desiredPackage.Key, out var package))
            {
                machinePackage.Package = package;
                package.MachinePackages.Add(machinePackage);
            }

            machine.MachinePackages.Add(machinePackage);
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
        if (synchronizationMode == SynchronizationMode.MachinesOnly)
        {
            if (finalState != InventorySynchronizationState.Warning)
            {
                return $"{MachinesOnlySummaryPrefix} : {validationResult.ImportedMachineCount} machine(s) lu(s).";
            }

            return $"{MachinesOnlySummaryPrefix} avec avertissements : {validationResult.ImportedMachineCount} machine(s) lu(s), {validationResult.IgnoredElementsCount} element(s) ignore(s), {validationResult.AnomalyCount} anomalie(s).";
        }

        if (synchronizationMode == SynchronizationMode.Sample)
        {
            if (finalState != InventorySynchronizationState.Warning)
            {
                return $"{SampleSummaryPrefix} : {validationResult.ImportedMachineCount} machine(s), {validationResult.ImportedPackageCount} package(s) lu(s).";
            }

            return $"{SampleSummaryPrefix} avec avertissements : {validationResult.ImportedMachineCount} machine(s), {validationResult.ImportedPackageCount} package(s) lu(s), {validationResult.IgnoredElementsCount} element(s) ignore(s), {validationResult.AnomalyCount} anomalie(s).";
        }

        var summary = $"{validationResult.ImportedMachineCount} machine(s) lue(s) depuis WAPT, {validationResult.ImportedPackageCount} package(s) cd48 installe(s) lus, {validationResult.IgnoredElementsCount} element(s) ignore(s).";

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
        if (synchronizationMode is SynchronizationMode.Sample or SynchronizationMode.MachinesOnly)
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

    private static string BuildInitializationProgressMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Preparation de la synchronisation WAPT complete...",
            SynchronizationMode.MachinesOnly => "Preparation de la synchronisation WAPT orientee machines...",
            SynchronizationMode.Sample => "Preparation de la synchronisation WAPT en echantillon...",
            _ => "Preparation de la synchronisation WAPT...",
        };
    }

    private static string BuildConnectionProgressMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Validation de la configuration WAPT et du filtrage cd48...",
            SynchronizationMode.MachinesOnly => "Validation de la configuration WAPT pour la lecture des machines...",
            SynchronizationMode.Sample => "Validation de la configuration WAPT pour l'echantillon cd48...",
            _ => "Validation de la configuration WAPT...",
        };
    }

    private static string BuildBridgeProgressMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Lecture du parc WAPT complet et des packages cd48...",
            SynchronizationMode.MachinesOnly => "Lecture du parc WAPT sans collecte des packages...",
            SynchronizationMode.Sample => "Lecture de l'echantillon WAPT et des packages cd48...",
            _ => "Lecture des donnees WAPT...",
        };
    }

    private static string BuildConfigurationFailureMessage(SynchronizationMode synchronizationMode, string diagnostic)
    {
        var prefix = synchronizationMode switch
        {
            SynchronizationMode.Standard => "Synchronisation WAPT impossible.",
            SynchronizationMode.MachinesOnly => "Synchronisation WAPT orientee machines impossible.",
            SynchronizationMode.Sample => "Synchronisation WAPT en echantillon impossible.",
            _ => "Synchronisation WAPT impossible.",
        };

        return $"{prefix} {diagnostic}";
    }

    private static string BuildBridgeOperationLabel(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "WAPT inventory synchronization",
            SynchronizationMode.MachinesOnly => "WAPT inventory machines-only synchronization",
            SynchronizationMode.Sample => "WAPT inventory sample synchronization",
            _ => "WAPT inventory synchronization",
        };
    }

    private static string BuildBridgeCancellationMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Synchronisation WAPT annulee avant la mise a jour du cache local.",
            SynchronizationMode.MachinesOnly => "Synchronisation WAPT orientee machines annulee avant la mise a jour du cache local.",
            SynchronizationMode.Sample => "Synchronisation WAPT en echantillon annulee avant la mise a jour du cache local.",
            _ => "Synchronisation WAPT annulee.",
        };
    }

    private static string BuildBridgeExecutionFailureMessage(SynchronizationMode synchronizationMode, string diagnostic)
    {
        var prefix = synchronizationMode switch
        {
            SynchronizationMode.Standard => "Lecture WAPT impossible.",
            SynchronizationMode.MachinesOnly => "Lecture WAPT orientee machines impossible.",
            SynchronizationMode.Sample => "Lecture WAPT en echantillon impossible.",
            _ => "Lecture WAPT impossible.",
        };

        return $"{prefix} {diagnostic}";
    }

    private static string BuildCancellationMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Synchronisation WAPT annulee.",
            SynchronizationMode.MachinesOnly => "Synchronisation WAPT orientee machines annulee.",
            SynchronizationMode.Sample => "Synchronisation WAPT en echantillon annulee.",
            _ => "Synchronisation WAPT annulee.",
        };
    }

    private static string BuildUnexpectedFailureDiagnostic(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Une erreur inattendue s'est produite pendant la synchronisation du parc WAPT.",
            SynchronizationMode.MachinesOnly => "Une erreur inattendue s'est produite pendant la synchronisation WAPT orientee machines.",
            SynchronizationMode.Sample => "Une erreur inattendue s'est produite pendant la synchronisation WAPT en echantillon.",
            _ => "Une erreur inattendue s'est produite pendant la synchronisation WAPT.",
        };
    }

    private static string BuildValidationProgressMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Validation du snapshot WAPT et filtrage des packages cd48...",
            SynchronizationMode.MachinesOnly => "Validation du snapshot WAPT oriente machines...",
            SynchronizationMode.Sample => "Validation du snapshot WAPT en echantillon...",
            _ => "Validation du snapshot WAPT...",
        };
    }

    private static string BuildCacheUpdateProgressMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Mise a jour du cache local avec toutes les machines et les packages cd48...",
            SynchronizationMode.MachinesOnly => "Mise a jour du cache local avec toutes les machines...",
            SynchronizationMode.Sample => "Mise a jour du cache local avec l'echantillon et les packages cd48...",
            _ => "Mise a jour du cache local...",
        };
    }

    private static string BuildMachineProgressMessage(SynchronizationMode synchronizationMode, int processedMachineCount, int totalMachineCount)
    {
        var label = synchronizationMode switch
        {
            SynchronizationMode.Standard => "machines WAPT",
            SynchronizationMode.MachinesOnly => "machines WAPT",
            SynchronizationMode.Sample => "machines WAPT de l'echantillon",
            _ => "machines WAPT",
        };

        return $"Traitement des {label}: {processedMachineCount}/{totalMachineCount}.";
    }

    private static string BuildFinalizationProgressMessage(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode switch
        {
            SynchronizationMode.Standard => "Finalisation de la synchronisation WAPT complete...",
            SynchronizationMode.MachinesOnly => "Finalisation de la synchronisation WAPT orientee machines...",
            SynchronizationMode.Sample => "Finalisation de la synchronisation WAPT en echantillon...",
            _ => "Finalisation de la synchronisation WAPT...",
        };
    }

    private static bool RequiresPackageFiltering(SynchronizationMode synchronizationMode)
    {
        return synchronizationMode is SynchronizationMode.Standard or SynchronizationMode.Sample;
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
        Standard,
        MachinesOnly,
        Sample,
    }

    private sealed class NormalizedMachineSnapshot
    {
        public string Hostname { get; set; } = string.Empty;

        public string? FullyQualifiedDomainName { get; set; }

        public string? WaptHostId { get; set; }

        public string? OperatingSystem { get; set; }

        public string? IpAddress { get; set; }

        public string? Site { get; set; }

        public string? OrganizationalUnit { get; set; }

        public string? DirectoryDistinguishedName { get; set; }

        public string? Status { get; set; }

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