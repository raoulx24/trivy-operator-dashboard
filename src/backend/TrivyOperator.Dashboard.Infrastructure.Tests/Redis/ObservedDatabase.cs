using StackExchange.Redis;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Redis;

// passes everything on to the real database; the tests can act before each command, for example write something between
// the read and the write of the code under test
public class ObservedDatabase : DispatchProxy
{
    private Action<string> beforeCommand = _ => { };
    private IDatabase database = null!;

    public static IDatabase Create(IDatabase database, Action<string> beforeCommand)
    {
        IDatabase proxy = Create<IDatabase, ObservedDatabase>();
        ((ObservedDatabase)proxy).database = database;
        ((ObservedDatabase)proxy).beforeCommand = beforeCommand;

        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        beforeCommand(targetMethod!.Name);

        try
        {
            return targetMethod.Invoke(database, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(ex.InnerException);
            throw;
        }
    }
}