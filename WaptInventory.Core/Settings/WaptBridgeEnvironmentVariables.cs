namespace WaptInventory.Core.Settings;

public static class WaptBridgeEnvironmentVariables
{
    public const string AuthenticationMode = "WAPTINVENTORY_WAPT_AUTHENTICATION_MODE";
    public const string ConfigPath = "WAPTINVENTORY_WAPT_CONFIG_PATH";
    public const string LocalPrivateKeySecret = "WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET";
    public const string RuntimeDirectory = "WAPTINVENTORY_WAPT_RUNTIME_DIR";
    public const string TimeoutSeconds = "WAPTINVENTORY_WAPT_TIMEOUT_SECONDS";
    public const string VerifySsl = "WAPTINVENTORY_WAPT_VERIFY_SSL";
    public const string ServerUrl = "WAPTINVENTORY_WAPT_SERVER_URL";
    public const string UserName = "WAPTINVENTORY_WAPT_USERNAME";
    public const string ClientPkcs12Path = "WAPTINVENTORY_WAPT_CLIENT_PKCS12";
    public const string ClientPkcs12Password = "WAPTINVENTORY_WAPT_CLIENT_PKCS12_PASSWORD";
    public const string ClientCertificatePath = "WAPTINVENTORY_WAPT_CLIENT_CERT";
    public const string ClientPrivateKeyPath = "WAPTINVENTORY_WAPT_CLIENT_KEY";
    public const string ClientPrivateKeyPassword = "WAPTINVENTORY_WAPT_CLIENT_KEY_PASSWORD";
    public const string ServerCertificateAuthorityPath = "WAPTINVENTORY_WAPT_CA_CERT";
}