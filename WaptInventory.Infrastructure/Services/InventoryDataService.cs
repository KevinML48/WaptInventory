using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Models;
using WaptInventory.Core.Services;
using WaptInventory.Infrastructure.Data;

namespace WaptInventory.Infrastructure.Services;

public sealed class InventoryDataService : IInventoryDataService
{
    private readonly SqliteAppDbContextFactory _dbContextFactory;

    public InventoryDataService(SqliteAppDbContextFactory dbContextFactory)
    {
        _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
    }

    public async Task<IReadOnlyList<AppSetting>> GetAppSettingsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.AppSettings
            .AsNoTracking()
            .OrderBy(setting => setting.Key)
            .ToListAsync(cancellationToken);
    }

    public async Task<string?> GetAppSettingValueAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.AppSettings
            .AsNoTracking()
            .Where(setting => setting.Key == key)
            .Select(setting => setting.Value)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<InventoryDashboardSummary> GetDashboardSummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        var machineCountTask = dbContext.Machines.AsNoTracking().CountAsync(cancellationToken);
        var packageCountTask = dbContext.Packages.AsNoTracking().CountAsync(cancellationToken);
        var installationCountTask = dbContext.MachinePackages.AsNoTracking().CountAsync(cancellationToken);

        await Task.WhenAll(machineCountTask, packageCountTask, installationCountTask);

        return new InventoryDashboardSummary
        {
            MachineCount = await machineCountTask,
            PackageCount = await packageCountTask,
            InstallationCount = await installationCountTask,
        };
    }

    public async Task<IReadOnlyList<MachineOverview>> GetMachineOverviewsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.Machines
            .AsNoTracking()
            .OrderBy(machine => machine.Hostname)
            .Select(machine => new MachineOverview
            {
                MachineId = machine.Id,
                Name = machine.Hostname,
                FullyQualifiedDomainName = machine.FullyQualifiedDomainName,
                Site = machine.Site,
                OrganizationalUnit = machine.OrganizationalUnit,
                DirectoryDistinguishedName = machine.DirectoryDistinguishedName,
                Status = machine.Status,
                LastContactAtUtc = machine.LastSeenAtUtc,
                PackageCount = machine.MachinePackages.Count,
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PackageOverview>> GetPackageOverviewsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.Packages
            .AsNoTracking()
            .OrderBy(package => package.Identifier)
            .Select(package => new PackageOverview
            {
                PackageId = package.Id,
                Name = string.IsNullOrWhiteSpace(package.DisplayName) ? package.Identifier : package.DisplayName,
                Identifier = package.Identifier,
                RepositoryVersion = package.RepositoryVersion,
                MachineCount = package.MachinePackages.Count,
                LastPresenceAtUtc = package.LastSeenAtUtc,
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Machine>> GetMachinesAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.Machines
            .AsNoTracking()
            .Include(machine => machine.MachinePackages)
            .ThenInclude(machinePackage => machinePackage.Package)
            .OrderBy(machine => machine.Hostname)
            .ToListAsync(cancellationToken);
    }

    public async Task<Machine?> GetMachineAsync(Guid machineId, CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.Machines
            .AsNoTracking()
            .Include(machine => machine.MachinePackages)
            .ThenInclude(machinePackage => machinePackage.Package)
            .SingleOrDefaultAsync(machine => machine.Id == machineId, cancellationToken);
    }

    public async Task<IReadOnlyList<Package>> GetPackagesAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.Packages
            .AsNoTracking()
            .Include(package => package.MachinePackages)
            .ThenInclude(machinePackage => machinePackage.Machine)
            .OrderBy(package => package.Identifier)
            .ToListAsync(cancellationToken);
    }

    public async Task<Package?> GetPackageAsync(Guid packageId, CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        return await dbContext.Packages
            .AsNoTracking()
            .Include(package => package.MachinePackages)
            .ThenInclude(machinePackage => machinePackage.Machine)
            .SingleOrDefaultAsync(package => package.Id == packageId, cancellationToken);
    }

    public async Task<IReadOnlyList<SyncHistory>> GetSyncHistoriesAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = _dbContextFactory.CreateDbContext();

        var syncHistories = await dbContext.SyncHistories
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return syncHistories
            .OrderByDescending(syncHistory => syncHistory.StartedAtUtc)
            .ToList();
    }

    public async Task SaveMachineAsync(Machine machine, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentException.ThrowIfNullOrWhiteSpace(machine.Hostname);

        await using var dbContext = _dbContextFactory.CreateDbContext();

        var machineId = machine.Id == Guid.Empty ? Guid.NewGuid() : machine.Id;
        var existingMachine = await dbContext.Machines.SingleOrDefaultAsync(existing => existing.Id == machineId, cancellationToken);

        if (existingMachine is null)
        {
            dbContext.Machines.Add(CreateMachineCopy(machine, machineId));
        }
        else
        {
            CopyMachineValues(machine, existingMachine);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SavePackageAsync(Package package, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(package.Identifier);

        await using var dbContext = _dbContextFactory.CreateDbContext();

        var packageId = package.Id == Guid.Empty ? Guid.NewGuid() : package.Id;
        var existingPackage = await dbContext.Packages.SingleOrDefaultAsync(existing => existing.Id == packageId, cancellationToken);

        if (existingPackage is null)
        {
            dbContext.Packages.Add(CreatePackageCopy(package, packageId));
        }
        else
        {
            CopyPackageValues(package, existingPackage);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceMachinePackagesAsync(Guid machineId, IEnumerable<MachinePackage> machinePackages, CancellationToken cancellationToken = default)
    {
        if (machineId == Guid.Empty)
        {
            throw new ArgumentException("Machine id must not be empty.", nameof(machineId));
        }

        ArgumentNullException.ThrowIfNull(machinePackages);

        var machinePackageList = machinePackages.ToList();

        foreach (var machinePackage in machinePackageList)
        {
            if (machinePackage.PackageId == Guid.Empty)
            {
                throw new ArgumentException("Package id must not be empty.", nameof(machinePackages));
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(machinePackage.InstalledVersion);
        }

        await using var dbContext = _dbContextFactory.CreateDbContext();

        var machineExists = await dbContext.Machines.AnyAsync(machine => machine.Id == machineId, cancellationToken);

        if (!machineExists)
        {
            throw new InvalidOperationException($"Machine '{machineId}' does not exist.");
        }

        var existingMachinePackages = await dbContext.MachinePackages
            .Where(machinePackage => machinePackage.MachineId == machineId)
            .ToListAsync(cancellationToken);

        if (existingMachinePackages.Count > 0)
        {
            dbContext.MachinePackages.RemoveRange(existingMachinePackages);
        }

        var newMachinePackages = machinePackageList.Select(machinePackage => new MachinePackage
        {
            MachineId = machineId,
            PackageId = machinePackage.PackageId,
            InstalledVersion = machinePackage.InstalledVersion,
            LastReportedAtUtc = machinePackage.LastReportedAtUtc,
        });

        dbContext.MachinePackages.AddRange(newMachinePackages);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddSyncHistoryAsync(SyncHistory syncHistory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(syncHistory);
        ArgumentException.ThrowIfNullOrWhiteSpace(syncHistory.Status);

        await using var dbContext = _dbContextFactory.CreateDbContext();

        var syncHistoryToSave = new SyncHistory
        {
            Id = syncHistory.Id == Guid.Empty ? Guid.NewGuid() : syncHistory.Id,
            StartedAtUtc = syncHistory.StartedAtUtc,
            CompletedAtUtc = syncHistory.CompletedAtUtc,
            Status = syncHistory.Status,
            MachinesProcessedCount = syncHistory.MachinesProcessedCount,
            PackagesProcessedCount = syncHistory.PackagesProcessedCount,
            IgnoredElementsCount = syncHistory.IgnoredElementsCount,
            AnomaliesCount = syncHistory.AnomaliesCount,
            ErrorMessage = syncHistory.ErrorMessage,
        };

        dbContext.SyncHistories.Add(syncHistoryToSave);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SetAppSettingValueAsync(string key, string? value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var dbContext = _dbContextFactory.CreateDbContext();

        var existingSetting = await dbContext.AppSettings.SingleOrDefaultAsync(setting => setting.Key == key, cancellationToken);

        if (existingSetting is null)
        {
            dbContext.AppSettings.Add(new AppSetting
            {
                Key = key,
                Value = value,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
            });
        }
        else
        {
            existingSetting.Value = value;
            existingSetting.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static Machine CreateMachineCopy(Machine source, Guid machineId)
    {
        return new Machine
        {
            Id = machineId,
            Hostname = source.Hostname,
            FullyQualifiedDomainName = source.FullyQualifiedDomainName,
            WaptHostId = source.WaptHostId,
            OperatingSystem = source.OperatingSystem,
            IpAddress = source.IpAddress,
            Site = source.Site,
            OrganizationalUnit = source.OrganizationalUnit,
            DirectoryDistinguishedName = source.DirectoryDistinguishedName,
            Status = source.Status,
            LastSeenAtUtc = source.LastSeenAtUtc,
        };
    }

    private static Package CreatePackageCopy(Package source, Guid packageId)
    {
        return new Package
        {
            Id = packageId,
            Identifier = source.Identifier,
            DisplayName = source.DisplayName,
            RepositoryVersion = source.RepositoryVersion,
            Description = source.Description,
            LastSeenAtUtc = source.LastSeenAtUtc,
        };
    }

    private static void CopyMachineValues(Machine source, Machine target)
    {
        target.Hostname = source.Hostname;
        target.FullyQualifiedDomainName = source.FullyQualifiedDomainName;
        target.WaptHostId = source.WaptHostId;
        target.OperatingSystem = source.OperatingSystem;
        target.IpAddress = source.IpAddress;
        target.Site = source.Site;
        target.OrganizationalUnit = source.OrganizationalUnit;
        target.DirectoryDistinguishedName = source.DirectoryDistinguishedName;
        target.Status = source.Status;
        target.LastSeenAtUtc = source.LastSeenAtUtc;
    }

    private static void CopyPackageValues(Package source, Package target)
    {
        target.Identifier = source.Identifier;
        target.DisplayName = source.DisplayName;
        target.RepositoryVersion = source.RepositoryVersion;
        target.Description = source.Description;
        target.LastSeenAtUtc = source.LastSeenAtUtc;
    }
}