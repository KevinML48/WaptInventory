using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using WaptInventory.Core.Settings;

namespace WaptInventory.Desktop.Services;

public sealed class ApplicationExceptionHandler
{
    private readonly LocalStorageSettings _localStorageSettings;

    public ApplicationExceptionHandler(LocalStorageSettings? localStorageSettings = null)
    {
        _localStorageSettings = localStorageSettings ?? new LocalStorageSettings();
    }

    public void RegisterGlobalHandlers(Application application)
    {
        ArgumentNullException.ThrowIfNull(application);

        application.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnCurrentDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnTaskSchedulerUnobservedTaskException;
    }

    public void Handle(Exception exception, string userMessage, bool shutdownApplication = false)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentException.ThrowIfNullOrWhiteSpace(userMessage);

        LogException(exception, userMessage);
        ShowUserMessage(userMessage, exception);

        if (shutdownApplication && Application.Current is not null)
        {
            Application.Current.Shutdown(-1);
        }
    }

    private void OnDispatcherUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Handle(e.Exception, "Une erreur inattendue a interrompu l'action en cours. L'application reste utilisable.");
        e.Handled = true;
    }

    private void OnCurrentDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception ?? new Exception("Unhandled non-Exception error.");
        Handle(exception, "Une erreur critique a provoque la fermeture de l'application.", true);
    }

    private void OnTaskSchedulerUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Handle(e.Exception, "Une erreur interne s'est produite pendant une operation en arriere-plan.");
        e.SetObserved();
    }

    private void ShowUserMessage(string userMessage, Exception exception)
    {
        var message = BuildDisplayMessage(userMessage, exception);

        if (Application.Current?.Dispatcher is { } dispatcher)
        {
            dispatcher.Invoke(() => MessageBox.Show(
                message,
                "WaptInventory",
                MessageBoxButton.OK,
                MessageBoxImage.Error));

            return;
        }

        MessageBox.Show(
            message,
            "WaptInventory",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private void LogException(Exception exception, string userMessage)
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

            var builder = new StringBuilder();
            builder.AppendLine($"[{DateTimeOffset.UtcNow:O}] Application exception");
            builder.AppendLine($"UserMessage: {userMessage}");
            builder.AppendLine($"ExceptionType: {exception.GetType().FullName}");
            builder.AppendLine($"ExceptionMessage: {exception.Message}");
            builder.AppendLine(exception.ToString());
            builder.AppendLine();

            File.AppendAllText(logFilePath, builder.ToString());
        }
        catch (Exception loggingException)
        {
            Trace.TraceError($"Unable to persist application error log: {loggingException.Message}");
        }
    }

    private static string BuildDisplayMessage(string userMessage, Exception exception)
    {
        return $"{userMessage}\n\n{MapExceptionMessage(exception)}\n\nLes details complets restent disponibles dans les logs.";
    }

    private static string MapExceptionMessage(Exception exception)
    {
        return exception switch
        {
            OperationCanceledException => "L'operation a ete annulee.",
            TimeoutException => "L'operation a pris trop de temps.",
            DbUpdateException => "Les donnees locales n'ont pas pu etre mises a jour.",
            InvalidOperationException => exception.Message,
            _ when string.IsNullOrWhiteSpace(exception.Message) => "Une erreur interne est survenue.",
            _ => exception.Message,
        };
    }

    private string GetLogFilePath()
    {
        return _localStorageSettings.GetLogFilePath("application-errors.log");
    }
}