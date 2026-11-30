namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Credentials;

public interface IRegistryCredentialProvider
{
    // the credential for a logical registry (host[:port]) and repository path; null = anonymous
    RegistryCredential? Find(string registry, string repositoryPath);
}
