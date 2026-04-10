namespace WaptInventory.Core.Settings;

public enum WaptAuthenticationMode
{
    Unspecified = 0,
    AutomaticFromLocalWapt = 1,
    UserNamePassword = 2,
    ClientCertificate = 3,
}

public static class WaptAuthenticationModeResolver
{
    public static WaptAuthenticationMode Resolve(WaptApplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return IsExplicit(settings.AuthenticationMode)
            ? settings.AuthenticationMode
            : Infer(settings);
    }

    public static WaptAuthenticationMode Infer(WaptApplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var hasExplicitUserCredentials = !string.IsNullOrWhiteSpace(settings.UserName)
            || !string.IsNullOrEmpty(settings.ConnectionPassword);
        var hasExplicitClientCertificate = !string.IsNullOrWhiteSpace(settings.ClientPkcs12Path)
            || !string.IsNullOrEmpty(settings.ClientPkcs12Password)
            || !string.IsNullOrWhiteSpace(settings.ClientCertificatePath)
            || !string.IsNullOrWhiteSpace(settings.ClientPrivateKeyPath);

        return (hasExplicitUserCredentials, hasExplicitClientCertificate) switch
        {
            (true, false) => WaptAuthenticationMode.UserNamePassword,
            (false, true) => WaptAuthenticationMode.ClientCertificate,
            _ => WaptAuthenticationMode.AutomaticFromLocalWapt,
        };
    }

    public static bool TryParse(string? value, out WaptAuthenticationMode authenticationMode)
    {
        if (Enum.TryParse(value, ignoreCase: true, out WaptAuthenticationMode parsedAuthenticationMode)
            && IsExplicit(parsedAuthenticationMode))
        {
            authenticationMode = parsedAuthenticationMode;
            return true;
        }

        authenticationMode = WaptAuthenticationMode.Unspecified;
        return false;
    }

    public static bool IsExplicit(WaptAuthenticationMode authenticationMode)
    {
        return authenticationMode is not WaptAuthenticationMode.Unspecified;
    }
}