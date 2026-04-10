namespace WaptInventory.Core.Services;

public interface ILocalWaptPrivateKeySecretProvider
{
    string? GetCurrentSecret();

    void ForgetCurrentSecret();

    Task<LocalWaptPrivateKeySecretPromptResult> PromptAsync(
        LocalWaptPrivateKeySecretPromptRequest request,
        CancellationToken cancellationToken = default);
}

public enum LocalWaptPrivateKeySecretPromptReason
{
    SecretRequired = 0,
    InvalidSecret = 1,
}

public sealed record LocalWaptPrivateKeySecretPromptRequest(
    LocalWaptPrivateKeySecretPromptReason Reason,
    string OperationLabel);

public sealed record LocalWaptPrivateKeySecretPromptResult(bool IsConfirmed, string? Secret)
{
    public static LocalWaptPrivateKeySecretPromptResult Confirmed(string secret)
    {
        return new LocalWaptPrivateKeySecretPromptResult(true, secret);
    }

    public static LocalWaptPrivateKeySecretPromptResult Cancelled()
    {
        return new LocalWaptPrivateKeySecretPromptResult(false, null);
    }
}