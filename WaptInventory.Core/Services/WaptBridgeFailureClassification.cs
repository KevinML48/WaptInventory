namespace WaptInventory.Core.Services;

public enum WaptBridgeFailureClassification
{
    None = 0,
    LocalWaptPrivateKeySecretRequired = 1,
    LocalWaptPrivateKeySecretInvalid = 2,
    LocalWaptAdminCredentialsRequired = 3,
    LocalWaptAdminCredentialsInvalid = 4,
    LocalWaptClientCertificateRejected = 5,
}