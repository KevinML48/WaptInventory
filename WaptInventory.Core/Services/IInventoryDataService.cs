using WaptInventory.Core.Models;

namespace WaptInventory.Core.Services;

public interface IInventoryDataService
{
    Task<IReadOnlyList<AppSetting>> GetAppSettingsAsync(CancellationToken cancellationToken = default);

    Task<string?> GetAppSettingValueAsync(string key, CancellationToken cancellationToken = default);

    Task<InventoryDashboardSummary> GetDashboardSummaryAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MachineOverview>> GetMachineOverviewsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PackageOverview>> GetPackageOverviewsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Machine>> GetMachinesAsync(CancellationToken cancellationToken = default);

    Task<Machine?> GetMachineAsync(Guid machineId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Package>> GetPackagesAsync(CancellationToken cancellationToken = default);

    Task<Package?> GetPackageAsync(Guid packageId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SyncHistory>> GetSyncHistoriesAsync(CancellationToken cancellationToken = default);

    Task SaveMachineAsync(Machine machine, CancellationToken cancellationToken = default);

    Task SavePackageAsync(Package package, CancellationToken cancellationToken = default);

    Task ReplaceMachinePackagesAsync(Guid machineId, IEnumerable<MachinePackage> machinePackages, CancellationToken cancellationToken = default);

    Task AddSyncHistoryAsync(SyncHistory syncHistory, CancellationToken cancellationToken = default);

    Task SetAppSettingValueAsync(string key, string? value, CancellationToken cancellationToken = default);
}