namespace WaptInventory.Desktop.Services;

public sealed class InventoryViewRefreshService
{
    private readonly List<Func<CancellationToken, Task>> _refreshActions = new();

    public void Register(Func<CancellationToken, Task> refreshAction)
    {
        ArgumentNullException.ThrowIfNull(refreshAction);

        if (_refreshActions.Contains(refreshAction))
        {
            return;
        }

        _refreshActions.Add(refreshAction);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        foreach (var refreshAction in _refreshActions.ToArray())
        {
            await refreshAction(cancellationToken);
        }
    }
}