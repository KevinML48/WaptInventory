using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.IO;
using WaptInventory.Core.Services;
using WaptInventory.Core.Settings;
using WaptInventory.Desktop.Services;

namespace WaptInventory.Desktop.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private static readonly IReadOnlyList<AuthenticationModeOption> AvailableAuthenticationModes =
    [
        new(WaptAuthenticationMode.AutomaticFromLocalWapt, "Automatique depuis WAPT local"),
        new(WaptAuthenticationMode.UserNamePassword, "Identifiant / mot de passe"),
        new(WaptAuthenticationMode.ClientCertificate, "Certificat client PKCS#12"),
    ];

    private readonly IApplicationSettingsService _applicationSettingsService;
    private readonly IInventoryDataService _inventoryDataService;
    private readonly ApplicationExceptionHandler _applicationExceptionHandler;
    private readonly IWaptConnectionTestService _waptConnectionTestService;
    private WaptApplicationSettings _loadedSettings = new();
    private WaptAuthenticationMode _authenticationMode = WaptAuthenticationMode.AutomaticFromLocalWapt;
    private bool _isSynchronizingAuthenticationMode;

    public SettingsViewModel(
        IApplicationSettingsService applicationSettingsService,
        IInventoryDataService inventoryDataService,
        ApplicationExceptionHandler applicationExceptionHandler,
        IWaptConnectionTestService waptConnectionTestService)
    {
        _applicationSettingsService = applicationSettingsService ?? throw new ArgumentNullException(nameof(applicationSettingsService));
        _inventoryDataService = inventoryDataService ?? throw new ArgumentNullException(nameof(inventoryDataService));
        _applicationExceptionHandler = applicationExceptionHandler ?? throw new ArgumentNullException(nameof(applicationExceptionHandler));
        _waptConnectionTestService = waptConnectionTestService ?? throw new ArgumentNullException(nameof(waptConnectionTestService));

        var localStorageSettings = _applicationSettingsService.GetLocalStorageSettings();
        DatabaseFilePath = localStorageSettings.GetDatabaseFilePath();
        LogsDirectoryPath = localStorageSettings.GetLogsDirectoryPath();
        TimeoutSecondsText = "90";
        SaveStatusText = "Chargement du profil de connexion...";
        LastSynchronizationText = "Aucune lecture WAPT enregistree.";
    }

    public string Title => "Connexion WAPT";

    public string Description => "Connectez l'application a un serveur WAPT existant en vous appuyant d'abord sur l'installation WAPT locale deja configuree sur ce poste. Les champs et certificats manuels ci-dessous restent disponibles en compatibilite avancee si necessaire.";

    public string DatabaseFilePath { get; }

    public string LogsDirectoryPath { get; }

    public bool IsBusy => IsSaving || IsTestingConfiguration;

    public bool CanSave => !IsBusy;

    public bool CanTestConfiguration => !IsBusy;

    public string SaveButtonText => IsSaving ? "Enregistrement..." : "Enregistrer le profil";

    public string TestConfigurationButtonText => IsTestingConfiguration ? "Connexion en cours..." : "Tester la connexion";

    public string BridgeModeTitle => GetBridgeModeTitle();

    public string BridgeModeDescription => GetBridgeModeDescription();

    public IReadOnlyList<AuthenticationModeOption> AuthenticationModes => AvailableAuthenticationModes;

    public WaptAuthenticationMode AuthenticationMode
    {
        get => _authenticationMode;
        set
        {
            var previousMode = _authenticationMode;
            if (!SetProperty(ref _authenticationMode, value))
            {
                return;
            }

            if (!_isSynchronizingAuthenticationMode
                && previousMode == WaptAuthenticationMode.AutomaticFromLocalWapt
                && value != WaptAuthenticationMode.AutomaticFromLocalWapt)
            {
                RestoreLoadedManualConnectionFields();
            }

            OnPropertyChanged(nameof(AuthenticationModeDescription));
            OnPropertyChanged(nameof(CanEditManualServerConfiguration));
            OnPropertyChanged(nameof(CanEditUserCredentials));
            OnPropertyChanged(nameof(UserCredentialsDescription));
            OnPropertyChanged(nameof(CanEditClientCertificate));
        }
    }

    public string AuthenticationModeDescription => GetAuthenticationModeDescription();

    public bool CanEditManualServerConfiguration => AuthenticationMode != WaptAuthenticationMode.AutomaticFromLocalWapt;

    public bool CanEditUserCredentials => AuthenticationMode != WaptAuthenticationMode.ClientCertificate;

    public string UserCredentialsDescription => GetUserCredentialsDescription();

    public bool CanEditClientCertificate => AuthenticationMode == WaptAuthenticationMode.ClientCertificate;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var applicationSettingsTask = _applicationSettingsService.GetWaptApplicationSettingsAsync(cancellationToken);
        var syncHistoriesTask = _inventoryDataService.GetSyncHistoriesAsync(cancellationToken);

        await Task.WhenAll(applicationSettingsTask, syncHistoriesTask);

        _loadedSettings = await applicationSettingsTask;
        var applicationSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(_loadedSettings);
        var lastSyncHistory = (await syncHistoriesTask).FirstOrDefault();

        _isSynchronizingAuthenticationMode = true;
        AuthenticationMode = WaptAuthenticationModeResolver.Resolve(_loadedSettings);
        _isSynchronizingAuthenticationMode = false;

        BridgeExecutablePath = applicationSettings.BridgeExecutablePath ?? string.Empty;
        BridgeScriptPath = applicationSettings.BridgeScriptPath ?? string.Empty;
        PythonExecutablePath = applicationSettings.PythonExecutablePath ?? string.Empty;
        ClientPkcs12Path = applicationSettings.ClientPkcs12Path ?? string.Empty;
        ClientPkcs12Password = applicationSettings.ClientPkcs12Password ?? string.Empty;
        ClientCertificatePath = applicationSettings.ClientCertificatePath ?? string.Empty;
        ClientPrivateKeyPath = applicationSettings.ClientPrivateKeyPath ?? string.Empty;
        ServerCertificateAuthorityPath = applicationSettings.ServerCertificateAuthorityPath ?? string.Empty;
        IsSslVerificationEnabled = applicationSettings.VerifySsl;
        WaptServerUrl = applicationSettings.WaptServerUrl ?? string.Empty;
        ConnectionProfileName = applicationSettings.ConnectionProfileName ?? string.Empty;
        UserName = applicationSettings.UserName ?? string.Empty;
        ConnectionPassword = applicationSettings.ConnectionPassword ?? string.Empty;
        BridgeArgumentsText = applicationSettings.BridgeArguments ?? string.Empty;
        WorkingDirectory = applicationSettings.WorkingDirectory ?? string.Empty;
        TimeoutSecondsText = applicationSettings.TimeoutSeconds.ToString();
        LastSynchronizationText = lastSyncHistory?.CompletedAtUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm")
            ?? lastSyncHistory?.StartedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm")
            ?? "Aucune lecture WAPT enregistree.";
        SaveStatusText = "Profil de connexion charge.";

        OnPropertyChanged(nameof(AuthenticationModeDescription));
        OnPropertyChanged(nameof(CanEditManualServerConfiguration));
        OnPropertyChanged(nameof(CanEditUserCredentials));
        OnPropertyChanged(nameof(UserCredentialsDescription));
        OnPropertyChanged(nameof(CanEditClientCertificate));
        OnPropertyChanged(nameof(BridgeModeTitle));
        OnPropertyChanged(nameof(BridgeModeDescription));
    }

    [ObservableProperty]
    private string bridgeExecutablePath = string.Empty;

    [ObservableProperty]
    private string bridgeScriptPath = string.Empty;

    [ObservableProperty]
    private string pythonExecutablePath = string.Empty;

    [ObservableProperty]
    private string clientPkcs12Path = string.Empty;

    [ObservableProperty]
    private string clientPkcs12Password = string.Empty;

    [ObservableProperty]
    private string clientCertificatePath = string.Empty;

    [ObservableProperty]
    private string clientPrivateKeyPath = string.Empty;

    [ObservableProperty]
    private string serverCertificateAuthorityPath = string.Empty;

    [ObservableProperty]
    private bool isSslVerificationEnabled = true;

    [ObservableProperty]
    private string waptServerUrl = string.Empty;

    [ObservableProperty]
    private string connectionProfileName = string.Empty;

    [ObservableProperty]
    private string userName = string.Empty;

    [ObservableProperty]
    private string connectionPassword = string.Empty;

    [ObservableProperty]
    private string bridgeArgumentsText = string.Empty;

    [ObservableProperty]
    private string workingDirectory = string.Empty;

    [ObservableProperty]
    private string timeoutSecondsText = string.Empty;

    [ObservableProperty]
    private string lastSynchronizationText = string.Empty;

    [ObservableProperty]
    private string saveStatusText = string.Empty;

    [ObservableProperty]
    private bool isSaving;

    [ObservableProperty]
    private bool isTestingConfiguration;

    partial void OnBridgeExecutablePathChanged(string value)
    {
        OnPropertyChanged(nameof(BridgeModeTitle));
        OnPropertyChanged(nameof(BridgeModeDescription));
    }

    partial void OnBridgeScriptPathChanged(string value)
    {
        OnPropertyChanged(nameof(BridgeModeTitle));
        OnPropertyChanged(nameof(BridgeModeDescription));
    }

    partial void OnIsSavingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanTestConfiguration));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(TestConfigurationButtonText));
        SaveCommand.NotifyCanExecuteChanged();
        TestConfigurationCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsTestingConfigurationChanged(bool value)
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanTestConfiguration));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(TestConfigurationButtonText));
        SaveCommand.NotifyCanExecuteChanged();
        TestConfigurationCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        SaveStatusText = "Verification du profil de connexion...";

        try
        {
            var applicationSettings = BuildValidatedSettings();
            SaveStatusText = "Enregistrement du profil de connexion...";

            await _applicationSettingsService.SaveWaptApplicationSettingsAsync(applicationSettings);
            await InitializeAsync();
            SaveStatusText = "Profil de connexion enregistre.";
        }
        catch (Exception exception) when (IsUserValidationException(exception))
        {
            SaveStatusText = exception.Message;
        }
        catch (Exception exception)
        {
            SaveStatusText = "Impossible d'enregistrer le profil de connexion.";
            _applicationExceptionHandler.Handle(exception, "Impossible d'enregistrer le profil de connexion de l'application.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanTestConfiguration))]
    private async Task TestConfigurationAsync()
    {
        IsTestingConfiguration = true;
        SaveStatusText = "Verification de la connexion WAPT...";

        try
        {
            var currentSettings = BuildCurrentSettings();
            var effectiveSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(currentSettings);

            SaveStatusText = "Test de connexion en cours...";

            var result = await _waptConnectionTestService.TestConnectionAsync(effectiveSettings);
            SaveStatusText = result.UserMessage;
        }
        catch (Exception exception)
        {
            SaveStatusText = "Impossible de terminer le test de connexion.";
            _applicationExceptionHandler.Handle(exception, "Impossible de tester la connexion WAPT.");
        }
        finally
        {
            IsTestingConfiguration = false;
        }
    }

    private WaptApplicationSettings BuildCurrentSettings()
    {
        var timeoutSeconds = int.TryParse(TimeoutSecondsText, out var parsedTimeoutSeconds)
            ? parsedTimeoutSeconds
            : 0;

        return new WaptApplicationSettings
        {
            AuthenticationMode = AuthenticationMode,
            BridgeExecutablePath = BridgeExecutablePath,
            BridgeScriptPath = BridgeScriptPath,
            PythonExecutablePath = PythonExecutablePath,
            ClientPkcs12Path = ClientPkcs12Path,
            ClientPkcs12Password = ClientPkcs12Password,
            ClientCertificatePath = ClientCertificatePath,
            ClientPrivateKeyPath = ClientPrivateKeyPath,
            ServerCertificateAuthorityPath = ServerCertificateAuthorityPath,
            VerifySsl = IsSslVerificationEnabled,
            WaptServerUrl = WaptServerUrl,
            ConnectionProfileName = ConnectionProfileName,
            UserName = UserName,
            ConnectionPassword = ConnectionPassword,
            BridgeArguments = BridgeArgumentsText,
            WorkingDirectory = WorkingDirectory,
            TimeoutSeconds = timeoutSeconds,
        };
    }

    private WaptApplicationSettings BuildValidatedSettings()
    {
        var rawApplicationSettings = BuildCurrentSettings();

        if (rawApplicationSettings.TimeoutSeconds <= 0)
        {
            throw new InvalidOperationException("Le timeout doit etre un entier strictement positif.");
        }

        var effectiveApplicationSettings = WaptInstalledConfigurationResolver.ResolveEffectiveSettings(rawApplicationSettings);
        WaptApplicationSettingsValidator.Validate(effectiveApplicationSettings);

        return WaptInstalledConfigurationResolver.PrepareForPersistence(rawApplicationSettings);
    }

    private static bool IsUserValidationException(Exception exception)
    {
        return exception is InvalidOperationException or ArgumentException or ArgumentOutOfRangeException or FormatException;
    }

    private string GetBridgeModeTitle()
    {
        if (!string.IsNullOrWhiteSpace(BridgeScriptPath))
        {
            return "Bridge WAPT local recommande";
        }

        if (!string.IsNullOrWhiteSpace(BridgeExecutablePath))
        {
            return "Mode technique alternatif actif";
        }

        return "Bridge WAPT local a completer";
    }

    private string GetBridgeModeDescription()
    {
        if (!string.IsNullOrWhiteSpace(BridgeScriptPath))
        {
            return "Mode recommande pour WaptInventory. Le bridge lit en priorite la configuration WAPT locale existante sur ce poste et reproduit le flux de la stack WAPT locale, avec le certificat et la cle du profil local puis, si l'API l'exige, un compte admin WAPT complementaire.";
        }

        if (!string.IsNullOrWhiteSpace(BridgeExecutablePath))
        {
            return "Un mode technique alternatif est configure. Utilisez-le seulement si votre installation en depend deja.";
        }

        return "Renseignez d'abord le bridge Python et laissez WaptInventory reutiliser l'installation WAPT locale. Les options techniques avancees restent secondaires et ne sont utiles qu'en cas de besoin.";
    }

    private string GetAuthenticationModeDescription()
    {
        return AuthenticationMode switch
        {
            WaptAuthenticationMode.UserNamePassword => "Utilise uniquement l'URL, l'identifiant et le mot de passe saisis dans cet ecran. Aucun certificat client local ou memorise n'est reinjecte pendant le test ou l'enregistrement.",
            WaptAuthenticationMode.ClientCertificate => "Utilise uniquement l'URL, la CA et le certificat client saisis dans cet ecran. Les identifiants et mots de passe de connexion sont ignores dans ce mode. Le format PKCS#12 reste recommande.",
            _ => "Reprend automatiquement le profil WAPT local detecte sur ce poste pour reutiliser la configuration serveur, le certificat client local et la cle locale. Les identifiants admin WAPT ci-dessous restent disponibles en complement si l'API du serveur les exige.",
        };
    }

    private string GetUserCredentialsDescription()
    {
        return AuthenticationMode switch
        {
            WaptAuthenticationMode.UserNamePassword => "Obligatoire dans ce mode. Utilise uniquement ce compte admin WAPT et son mot de passe pour acceder a l'API serveur.",
            WaptAuthenticationMode.ClientCertificate => "Ignore dans ce mode.",
            _ => "Optionnel mais recommande si votre API WAPT demande un compte admin en plus du profil local. Le bridge conserve le certificat, la cle locale et ajoute ces identifiants admin si le serveur les exige.",
        };
    }

    private void RestoreLoadedManualConnectionFields()
    {
        WaptServerUrl = _loadedSettings.WaptServerUrl ?? string.Empty;
        UserName = _loadedSettings.UserName ?? string.Empty;
        ConnectionPassword = _loadedSettings.ConnectionPassword ?? string.Empty;
        ClientPkcs12Path = _loadedSettings.ClientPkcs12Path ?? string.Empty;
        ClientPkcs12Password = _loadedSettings.ClientPkcs12Password ?? string.Empty;
        ClientCertificatePath = _loadedSettings.ClientCertificatePath ?? string.Empty;
        ClientPrivateKeyPath = _loadedSettings.ClientPrivateKeyPath ?? string.Empty;
        ServerCertificateAuthorityPath = _loadedSettings.ServerCertificateAuthorityPath ?? string.Empty;
    }

    public sealed record AuthenticationModeOption(WaptAuthenticationMode Mode, string Title);
}
