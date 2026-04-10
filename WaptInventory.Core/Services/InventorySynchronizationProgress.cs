namespace WaptInventory.Core.Services;

public sealed class InventorySynchronizationProgress
{
    private InventorySynchronizationProgress(int percentage, string message)
    {
        if (percentage is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(percentage), "Percentage must be between 0 and 100.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Percentage = percentage;
        Message = message;
    }

    public int Percentage { get; }

    public string Message { get; }

    public static InventorySynchronizationProgress Create(int percentage, string message)
    {
        return new InventorySynchronizationProgress(percentage, message);
    }
}