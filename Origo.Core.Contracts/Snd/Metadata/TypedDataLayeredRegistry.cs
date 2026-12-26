using System;
using System.Threading;

namespace Origo.Core.Snd.Metadata;

/// <summary>
///     Provides extensibility hooks for adapter layers to contribute
///     their own typed kind mappings, object conversion, and factory logic.
///     Adapter assemblies register callbacks via <c>[ModuleInitializer]</c>
///     by calling the <c>Register*</c> methods.
/// </summary>
internal static class TypedDataLayeredRegistry
{
    private static Func<Type, byte>[]? _kindResolverHandlers;

    private static Func<byte, object, (InlineBits16 inlineBits, object? refValue)?>[]? _fromObjectHandlers;

    private static Func<TypedData, object?>[]? _toObjectHandlers;

    private static Func<TypedData, TypedData, bool?>[]? _equalsHandlers;

    private static Func<TypedData, int?>[]? _getHashCodeHandlers;

    private static readonly Lock _registrationGate = new();

    internal static void RegisterKindResolver(Func<Type, byte> resolver) =>
        Register(ref _kindResolverHandlers, resolver);

    internal static void RegisterFromObjectFallback(
        Func<byte, object, (InlineBits16 inlineBits, object? refValue)?> fallback) =>
        Register(ref _fromObjectHandlers, fallback);

    internal static void RegisterToObjectFallback(Func<TypedData, object?> fallback) =>
        Register(ref _toObjectHandlers, fallback);

    internal static void RegisterEqualsFallback(Func<TypedData, TypedData, bool?> fallback) =>
        Register(ref _equalsHandlers, fallback);

    internal static void RegisterGetHashCodeFallback(Func<TypedData, int?> fallback) =>
        Register(ref _getHashCodeHandlers, fallback);

    private static void Register<T>(ref T[]? handlers, T handler)
    {
        lock (_registrationGate)
        {
            T[] next = handlers is null ? [handler] : [.. handlers, handler];
            Volatile.Write(ref handlers, next);
        }
    }

    internal static Func<Type, byte>[]? KindResolverHandlers =>
        Volatile.Read(ref _kindResolverHandlers);

    internal static byte ResolveKind(Type type)
    {
        var handlers = Volatile.Read(ref _kindResolverHandlers);
        if (handlers is null) return 0;
        foreach (var handler in handlers)
        {
            var kind = handler(type);
            if (kind != 0) return kind;
        }
        return 0;
    }

    internal static (InlineBits16 inlineBits, object? refValue)? ResolveFromObject(byte kind, object value)
    {
        var handlers = Volatile.Read(ref _fromObjectHandlers);
        if (handlers is null) return null;
        foreach (var handler in handlers)
        {
            var result = handler(kind, value);
            if (result.HasValue) return result;
        }
        return null;
    }

    internal static object? ResolveToObject(TypedData td)
    {
        var handlers = Volatile.Read(ref _toObjectHandlers);
        if (handlers is null) return null;
        foreach (var handler in handlers)
        {
            var result = handler(td);
            if (result is not null) return result;
        }
        return null;
    }

    internal static bool? ResolveEquals(TypedData a, TypedData b)
    {
        var handlers = Volatile.Read(ref _equalsHandlers);
        if (handlers is null) return null;
        foreach (var handler in handlers)
        {
            var result = handler(a, b);
            if (result.HasValue) return result;
        }
        return null;
    }

    internal static bool TryResolveGetHashCode(TypedData td, out int hashCode)
    {
        var handlers = Volatile.Read(ref _getHashCodeHandlers);
        if (handlers is not null)
        {
            foreach (var handler in handlers)
            {
                var result = handler(td);
                if (result.HasValue)
                {
                    hashCode = result.Value;
                    return true;
                }
            }
        }
        hashCode = 0;
        return false;
    }
}
