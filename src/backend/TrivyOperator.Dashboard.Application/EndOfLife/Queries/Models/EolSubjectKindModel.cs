using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;

namespace TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;

// the kind of subject a caller asks the end of life service about; mirrors the domain EolSubjectKind
public enum EolSubjectKindModel
{
    Os,
}

public static class EolSubjectKindModelExtensions
{
    public static EolSubjectKind ToEolSubjectKind(this EolSubjectKindModel kind) =>
        kind switch
        {
            EolSubjectKindModel.Os => EolSubjectKind.Os,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
}
