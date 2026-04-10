using WaptInventory.Core.Settings;

namespace WaptInventory.Core.Services;

public interface IApplicationSettingsService
{
    Task<WaptApplicationSettings> GetWaptApplicationSettingsAsync(CancellationToken cancellationToken = default);

    LocalStorageSettings GetLocalStorageSettings();

    Task SaveWaptApplicationSettingsAsync(WaptApplicationSettings settings, CancellationToken cancellationToken = default);
}