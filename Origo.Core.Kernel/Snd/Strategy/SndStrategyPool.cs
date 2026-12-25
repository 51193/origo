using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Logging;

namespace Origo.Core.Snd.Strategy;

/// <summary>
///     Pool responsible for managing and reusing strategy instances by index.
///     Does not use reflection-based auto-collection; instead, explicit registration
///     is used to improve controllability and testability. Only allows acquiring instances
///     via the generic <see cref="GetStrategy{TBase}" />; if the instance type corresponding
///     to the index does not match the generic type parameter, an exception is thrown with no fallback.
/// </summary>
internal sealed class SndStrategyPool
{
    private readonly Dictionary<string, (Type StrategyType, Func<BaseStrategy> Factory)> _factories = [];
    private readonly ILogger _logger;
    private readonly Dictionary<string, BaseStrategy> _pool = [];
    private readonly Dictionary<string, LifecycleStrategyOrder.Declaration> _orderingDeclarations = [];
    private LifecycleStrategyOrder.CompiledOrder? _compiledOrder;
    private readonly Dictionary<string, int> _refCounts = [];

    public SndStrategyPool(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public void Register(Type strategyType, Func<BaseStrategy> factory)
    {
        ArgumentNullException.ThrowIfNull(strategyType);
        if (!typeof(BaseStrategy).IsAssignableFrom(strategyType))
            throw new ArgumentException(
                $"Strategy type '{strategyType.FullName}' must derive from {nameof(BaseStrategy)}.",
                nameof(strategyType));
        if (_compiledOrder is not null)
            throw new InvalidOperationException("Strategy registration is closed. Register every strategy during startup.");
        if (strategyType.IsAbstract || !strategyType.IsSealed)
            throw new InvalidOperationException(
                $"Strategy type '{strategyType.FullName}' must be sealed. " +
                "Shared pooled strategies are singletons and must not be inheritable.");
        if (strategyType.ContainsGenericParameters)
            throw new InvalidOperationException(
                $"Strategy type '{strategyType.FullName}' is an open generic type and cannot be registered. " +
                "Register a closed concrete strategy type instead.");
        ValidateStrategyType(strategyType, out var invalidMembers);
        if (invalidMembers.Length > 0)
            throw new InvalidOperationException(
                $"Strategy type '{strategyType.FullName}' declares invalid members ({invalidMembers}); " +
                "shared pooled strategies must be stateless.");
        var attribute = ResolveRequiredAttribute(strategyType);
        var index = attribute.Index;
        ArgumentNullException.ThrowIfNull(factory);
        if (_factories.ContainsKey(index))
            throw new InvalidOperationException(
                $"Strategy index '{index}' is already registered. " +
                "Each strategy index must map to exactly one strategy type.");
        var declaration = LifecycleStrategyOrder.ReadDeclaration(strategyType, attribute, index);
        _orderingDeclarations.Add(index, declaration);
        _factories.Add(index, (strategyType, factory));
    }

    public void Register<TStrategy>(Func<TStrategy> factory) where TStrategy : BaseStrategy
    {
        ArgumentNullException.ThrowIfNull(factory);
        Register(typeof(TStrategy), () => factory());
    }

    internal bool IsRegistered(string index) => _factories.ContainsKey(index);

    internal void ValidateRegisteredType<TBase>(string index) where TBase : BaseStrategy
    {
        if (string.IsNullOrWhiteSpace(index))
            throw new ArgumentException("Strategy index cannot be null or whitespace.", nameof(index));
        if (!_factories.TryGetValue(index, out var registration))
            throw new InvalidOperationException($"Strategy factory for '{index}' not found.");
        if (!typeof(TBase).IsAssignableFrom(registration.StrategyType))
            throw new InvalidOperationException(
                $"Strategy '{index}' registered type '{registration.StrategyType.FullName}' " +
                $"is not assignable to '{typeof(TBase).FullName}'.");
    }

    internal IReadOnlyCollection<string> EnumerateRegisteredIndices() => [.. _factories.Keys];

    public TBase GetStrategy<TBase>(string index) where TBase : BaseStrategy
    {
        if (_pool.TryGetValue(index, out var strategy))
        {
            if (strategy is not TBase typed)
                throw new InvalidOperationException(
                    $"Strategy '{index}' instance type '{strategy.GetType().FullName}' is not assignable to '{typeof(TBase).FullName}'.");
            _refCounts[index]++;
            return typed;
        }

        if (_factories.TryGetValue(index, out var registration))
        {
            strategy = registration.Factory() ?? throw new InvalidOperationException(
                $"Strategy factory for '{index}' returned null. Strategy factories must return a non-null strategy instance.");
            if (strategy.GetType() != registration.StrategyType)
                throw new InvalidOperationException(
                    $"Strategy factory for '{index}' returned '{strategy.GetType().FullName}', " +
                    $"expected registered type '{registration.StrategyType.FullName}'.");
            if (strategy is not TBase typed)
                throw new InvalidOperationException(
                    $"Strategy '{index}' instance type '{strategy.GetType().FullName}' is not assignable to '{typeof(TBase).FullName}'.");
            _pool[index] = strategy;
            _refCounts[index] = 1;
            _logger.Log(LogLevel.Debug, nameof(SndStrategyPool),
                new LogMessageBuilder().AddContext("strategyIndex", index).Build("Created new strategy instance."));
            return typed;
        }

        throw new InvalidOperationException($"Strategy factory for '{index}' not found.");
    }

    public void ReleaseStrategy(string index)
    {
        if (!_refCounts.TryGetValue(index, out var count))
            throw new InvalidOperationException(
                $"Cannot release strategy '{index}': not acquired or already fully released.");

        count--;
        if (count == 0)
        {
            _pool.Remove(index);
            _refCounts.Remove(index);
            _logger.Log(LogLevel.Debug, nameof(SndStrategyPool),
                new LogMessageBuilder().AddContext("strategyIndex", index).Build("Released strategy instance."));
        }
        else
        {
            _refCounts[index] = count;
        }
    }

    internal void SealRegistration()
    {
        _compiledOrder ??= LifecycleStrategyOrder.Build(_orderingDeclarations);
    }

    internal int GetLifecycleOrder(string index)
    {
        SealRegistration();
        return _compiledOrder!.Value.Order.TryGetValue(index, out var order)
            ? order
            : throw new InvalidOperationException($"Strategy '{index}' is not a registered lifecycle strategy.");
    }

    internal int GetLifecyclePhase(string index)
    {
        SealRegistration();
        return _compiledOrder!.Value.Phases.TryGetValue(index, out var phase)
            ? phase
            : throw new InvalidOperationException($"Strategy '{index}' is not a registered lifecycle strategy.");
    }

    internal IReadOnlyList<int> GetLifecyclePhases()
    {
        SealRegistration();
        return _compiledOrder!.Value.DistinctPhases;
    }

    /// <summary>
    ///     Emits a warning for every strategy whose pool reference count is
    ///     still non-zero. Called by SndContext workflow teardown so leaked
    ///     strategy references stay observable in production logs, not only
    ///     in test assertions.
    /// </summary>
    internal void LogPoolLeaks()
    {
        foreach (var (index, count) in _refCounts)
        {
            if (count > 0)
            {
                _logger.Log(LogLevel.Warning, nameof(SndStrategyPool),
                    new LogMessageBuilder()
                        .AddContext("strategyIndex", index)
                        .AddContext("refCount", count)
                        .Build("Strategy leak detected — non-zero reference count at teardown."));
            }
        }
    }

    private static StrategyIndexAttribute ResolveRequiredAttribute(Type strategyType)
    {
        var attr = strategyType.GetCustomAttribute<StrategyIndexAttribute>() ?? throw new InvalidOperationException(
                $"Strategy type '{strategyType.FullName}' must declare [StrategyIndex(\"...\")].");
        if (string.IsNullOrWhiteSpace(attr.Index))
            throw new InvalidOperationException(
                $"Strategy type '{strategyType.FullName}' has an empty StrategyIndexAttribute value.");
        return attr;
    }

    internal static string[] RequireDistinctIndices(IEnumerable<string> indices, string field)
    {
        ArgumentNullException.ThrowIfNull(indices);
        var registeredIndices = indices.ToArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var index in registeredIndices)
            if (!seen.Add(index))
                throw new InvalidOperationException(
                    $"Strategy index '{index}' appears more than once in {field}. " +
                    "Each strategy index can be attached to an entity at most once.");
        return registeredIndices;
    }

    internal static bool ValidateStrategyType(Type strategyType, out string invalidMembers)
    {
        ArgumentNullException.ThrowIfNull(strategyType);
        var names = new List<string>();
        if (typeof(IDisposable).IsAssignableFrom(strategyType)
            || typeof(IAsyncDisposable).IsAssignableFrom(strategyType))
            names.Add($"{strategyType.Name} (IDisposable)");

        var baseType = typeof(BaseStrategy);
        var current = strategyType;
        while (current is not null && current != baseType && current != typeof(object))
        {
            var fields = current.GetFields(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            foreach (var field in fields)
            {
                if (field.IsLiteral)
                    continue;
                if (!field.IsInitOnly || !IsDeeplyImmutableType(field.FieldType, []))
                    names.Add($"{current.Name}.{field.Name}");
            }

            var writableProperties = current.GetProperties(
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(p => p.SetMethod is { } setter && !IsInitOnlySetter(setter))
                .Select(p => $"{current.Name}.{p.Name}");
            names.AddRange(writableProperties);

            current = current.BaseType;
        }

        invalidMembers = string.Join(", ", names);
        return names.Count == 0;
    }

    private static bool IsDeeplyImmutableType(Type type, HashSet<Type> visiting)
    {
        if (type == typeof(nint) || type == typeof(nuint))
            return false;

        if (type.IsPrimitive || type.IsEnum)
            return true;

        if (type == typeof(string)
            || type == typeof(decimal)
            || type == typeof(Guid)
            || type == typeof(DateTime)
            || type == typeof(DateTimeOffset)
            || type == typeof(TimeSpan)
            || type == typeof(DateOnly)
            || type == typeof(TimeOnly)
            || type == typeof(Half)
            || type == typeof(Int128)
            || type == typeof(UInt128)
            || type == typeof(Type)
            || type == typeof(ILogger))
            return true;

        var nullableUnderlying = Nullable.GetUnderlyingType(type);
        if (nullableUnderlying is not null)
            return IsDeeplyImmutableType(nullableUnderlying, visiting);

        if (type.IsArray)
            return false;

        if (typeof(IDisposable).IsAssignableFrom(type)
            || typeof(IAsyncDisposable).IsAssignableFrom(type))
            return false;

        if (type.IsGenericType && !type.IsNested && IsKnownImmutableCollectionDefinition(type.GetGenericTypeDefinition()))
        {
            return type.GetGenericArguments().All(arg => IsDeeplyImmutableType(arg, visiting));
        }

        if (type.IsInterface || type.IsAbstract || !type.IsSealed)
            return false;

        if (!visiting.Add(type))
            return true;

        try
        {
            var current = type;
            while (current is not null && current != typeof(object) && current != typeof(ValueType))
            {
                var instanceFields = current.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                foreach (var field in instanceFields)
                {
                    // Structs stored in a readonly strategy field cannot be mutated in place
                    // (C# emits defensive copies on non-readonly struct calls), as long as all
                    // of their own fields are deeply immutable.
                    if (!type.IsValueType && !field.IsInitOnly)
                        return false;
                    if (!IsDeeplyImmutableType(field.FieldType, visiting))
                        return false;
                }

                current = current.BaseType;
            }

            return true;
        }
        finally
        {
            visiting.Remove(type);
        }
    }

    private static bool IsInitOnlySetter(MethodInfo setter) =>
        Array.IndexOf(setter.ReturnParameter.GetRequiredCustomModifiers(), typeof(IsExternalInit)) >= 0;

    private static bool IsKnownImmutableCollectionDefinition(Type genericDefinition) =>
        genericDefinition.Namespace == "System.Collections.Immutable"
        && genericDefinition.Name is
            "ImmutableArray`1"
            or "ImmutableList`1"
            or "ImmutableHashSet`1"
            or "ImmutableDictionary`2"
            or "ImmutableQueue`1"
            or "ImmutableStack`1"
            or "ImmutableSortedSet`1"
            or "ImmutableSortedDictionary`2";
}
