using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ExposedSecrets;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using SecretPersistenceModel = TrivyOperator.Dashboard.Infrastructure.Trivy.PersistenceModels.SecretPersistenceModel;

namespace TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToPersistence;

public static class SecretPersistenceMapper
{
    public static SecretPersistenceModel ToPersistenceModel(this Secret domain) => new(
        domain.Rule.Category.Value,
        domain.Rule.RuleId.Value,
        domain.Rule.Severity.Value,
        domain.Rule.Title.Value,
        domain.Match.Value,
        domain.Target.Value
    );

    public static Secret ToDomain(this SecretPersistenceModel dto) => new(
        new Rule(
            new Category(dto.Category),
            new RuleId(dto.RuleId),
            new Severity(dto.Severity),
            new Title(dto.RuleTitle)
        ),
        new Match(dto.Match),
        new Target(dto.Target)
    );
}
