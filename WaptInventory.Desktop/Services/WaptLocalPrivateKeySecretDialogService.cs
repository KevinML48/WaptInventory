using System.Windows;
using WaptInventory.Core.Services;
using WaptInventory.Desktop.Views;

namespace WaptInventory.Desktop.Services;

public sealed class WaptLocalPrivateKeySecretDialogService : ILocalWaptPrivateKeySecretProvider
{
    private string? _currentSecret;

    public string? GetCurrentSecret()
    {
        return _currentSecret;
    }

    public void ForgetCurrentSecret()
    {
        _currentSecret = null;
    }

    public async Task<LocalWaptPrivateKeySecretPromptResult> PromptAsync(
        LocalWaptPrivateKeySecretPromptRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var application = Application.Current;
        if (application is null)
        {
            return LocalWaptPrivateKeySecretPromptResult.Cancelled();
        }

        return await application.Dispatcher.InvokeAsync(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var dialog = new LocalWaptPrivateKeySecretDialog(
                BuildDialogTitle(request),
                BuildDialogMessage(request));

            if (application.MainWindow is Window owner && owner.IsLoaded)
            {
                dialog.Owner = owner;
            }

            var accepted = dialog.ShowDialog() == true;
            if (!accepted || string.IsNullOrEmpty(dialog.EnteredSecret))
            {
                return LocalWaptPrivateKeySecretPromptResult.Cancelled();
            }

            _currentSecret = dialog.EnteredSecret;
            return LocalWaptPrivateKeySecretPromptResult.Confirmed(dialog.EnteredSecret);
        }).Task;
    }

    private static string BuildDialogTitle(LocalWaptPrivateKeySecretPromptRequest request)
    {
        return request.Reason == LocalWaptPrivateKeySecretPromptReason.InvalidSecret
            ? "Secret de cle WAPT locale incorrect"
            : "Secret de cle WAPT locale requis";
    }

    private static string BuildDialogMessage(LocalWaptPrivateKeySecretPromptRequest request)
    {
        var operationLabel = string.IsNullOrWhiteSpace(request.OperationLabel)
            ? "cette operation"
            : request.OperationLabel.Trim();

        return request.Reason == LocalWaptPrivateKeySecretPromptReason.InvalidSecret
            ? $"Le secret precedemment utilise pour deverrouiller la cle privee du profil WAPT local a ete refuse. Saisissez le bon secret pour poursuivre {operationLabel}."
            : $"Le profil WAPT local detecte sur ce poste utilise une cle privee chiffree. Saisissez son secret pour poursuivre {operationLabel}.";
    }
}