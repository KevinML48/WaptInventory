namespace WaptInventory.Core.Services;

public enum InventorySynchronizationState
{
    Success = 0,
    Warning,
    Failed,
    Cancelled,
}