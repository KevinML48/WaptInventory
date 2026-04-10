using WaptInventory.Core.Settings;

namespace WaptInventory.Core.Services;

public interface IWaptConnectionTestService
{
    Task<WaptConnectionTestResult> TestConnectionAsync(
        WaptApplicationSettings settings,
        CancellationToken cancellationToken = default);
}