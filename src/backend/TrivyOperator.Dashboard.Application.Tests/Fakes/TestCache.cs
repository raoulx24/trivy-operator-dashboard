using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// the cache of the hosted services, without the metrics of the real one
internal sealed class TestCache<TKey, TValue> : ConcurrentDictionary<TKey, TValue>, ICache<TKey, TValue>
    where TKey : notnull;