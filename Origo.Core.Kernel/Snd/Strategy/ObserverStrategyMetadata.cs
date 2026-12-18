using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;

namespace Origo.Core.Snd.Strategy;

internal static class ObserverStrategyMetadata
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyCollection<string>> _cache = new();

    internal static IReadOnlyCollection<string> GetDataKeys(Type observerStrategyType)
    {
        return _cache.GetOrAdd(observerStrategyType, static type =>
        {
            var attributes = type.GetCustomAttributes<ObserveDataAttribute>(false);

            var keys = new List<string>();
            foreach (var attr in attributes)
                if (!string.IsNullOrWhiteSpace(attr.DataKey) && !keys.Contains(attr.DataKey))
                    keys.Add(attr.DataKey);

            return keys.AsReadOnly();
        });
    }
}
