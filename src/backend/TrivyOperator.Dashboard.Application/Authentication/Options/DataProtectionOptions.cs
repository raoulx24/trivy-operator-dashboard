namespace TrivyOperator.Dashboard.Application.Authentication.Options;

// the ASP.NET Data Protection key ring (encrypts the auth and the OIDC correlation/nonce cookies)
// KeysPath - a writable folder (Helm: an emptyDir at /data-protection-keys); created if missing.
// Empty: the ASP.NET default location, which in the container (read-only root filesystem) means in memory: a restart
// signs everybody out
public class DataProtectionOptions
{
    public string? KeysPath { get; init; }
}
