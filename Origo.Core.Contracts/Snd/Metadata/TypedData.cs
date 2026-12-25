using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Origo.Core.Snd.Metadata;

/// <summary>
///     Contiguous, 8-byte-aligned 16-byte unmanaged inline payload stored inside
///     <see cref="TypedData" />. Using a dedicated sequential struct guarantees
///     bytes 0..15 stay contiguous even though <see cref="TypedData" /> carries
///     a managed reference (<c>_ref</c>) and therefore uses <see cref="LayoutKind.Auto" />.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = ByteSize)]
internal readonly struct InlineBits16
{
    internal const int ByteSize = 16;

    internal readonly long Lo;
    internal readonly long Hi;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal InlineBits16(long lo)
    {
        Lo = lo;
        Hi = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool CanInline<T>() =>
        typeof(T).IsValueType
        && !RuntimeHelpers.IsReferenceOrContainsReferences<T>()
        && Unsafe.SizeOf<T>() <= ByteSize;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static InlineBits16 FromValue<T>(T value)
    {
        InlineBits16 storage = default;
        Unsafe.WriteUnaligned(ref Unsafe.As<InlineBits16, byte>(ref storage), value);
        return storage;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T ToValue<T>() =>
        Unsafe.ReadUnaligned<T>(ref Unsafe.As<InlineBits16, byte>(ref Unsafe.AsRef(in this)));
}

/// <summary>
///     Tagged-union struct for zero-boxing storage of registered value types
///     up to 16 bytes (including 64-bit primitives and 16-byte engine structs
///     such as <c>Vector3</c>, <c>Quaternion</c>, <c>Color</c>, and <c>Rect2</c>).
///     The Source Generator reads <see cref="SndInlineTypesAttribute" /> and
///     generates type-specific constructors, accessors, and factory methods.
/// </summary>
public readonly partial struct TypedData : IEquatable<TypedData>
{
    internal static readonly Type?[] KindTypeMap = new Type?[256];
    internal static readonly bool[] KindInlineMap = new bool[256];

    /// <summary>
    ///     The reserved kind sentinel for type-erased (unregistered) values.
    ///     Cannot be registered via <see cref="RegisterKind" />; registering it
    ///     throws <see cref="ArgumentOutOfRangeException" />.
    /// </summary>
    public const byte UnregisteredKind = 255;

    internal readonly byte _kind;
    internal readonly InlineBits16 _inline;
    internal readonly object? _ref;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TypedData(byte kind, long inlineBits, object? refValue)
    {
        _kind = kind;
        _inline = new InlineBits16(inlineBits);
        _ref = refValue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TypedData(byte kind, InlineBits16 inline, object? refValue)
    {
        _kind = kind;
        _inline = inline;
        _ref = refValue;
    }

    /// <summary>
    ///     The runtime type of the stored value: the registered type for
    ///     registered kinds, or the value's runtime type for unregistered
    ///     reference values.
    /// </summary>
    public Type DataType
    {
        get
        {
            if (_kind == UnregisteredKind) return _ref?.GetType() ?? typeof(object);
            return Volatile.Read(ref KindTypeMap[_kind]) ?? typeof(object);
        }
    }

    /// <summary>
    ///     Whether this instance is the null sentinel (kind 0, no value).
    /// </summary>
    public bool IsNull => _kind == 0;

    /// <summary>Gets the null sentinel instance (kind 0, no value).</summary>
    public static TypedData Null => default;

    /// <summary>
    ///     Creates a <see cref="TypedData" /> wrapping any non-null value,
    ///     using inline storage for registered home/adapter types and reference
    ///     storage otherwise.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The non-null value to wrap.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TypedData From<T>(T value)
    {
        if (value is null)
            throw new ArgumentNullException(nameof(value), "Use TypedData.Null instead of passing null to TypedData.From.");
        return TypedDataFactory<T>.Create(value);
    }

    /// <summary>
    ///     Registers the CLR type for a kind byte. Idempotent for the same
    ///     type; registering a different type to an already-occupied kind
    ///     throws <see cref="InvalidOperationException" />.
    /// </summary>
    /// <param name="kind">The kind byte to register. Kind 0 (null sentinel) is
    ///     ignored; kind <see cref="UnregisteredKind" /> is rejected.</param>
    /// <param name="type">The CLR type to map to <paramref name="kind" />.</param>
    /// <param name="isInline">
    ///     Whether the registered value type is stored inline in <see cref="InlineBits16" />
    ///     with adapter <c>ToObject</c>/<c>FromObject</c>/<c>Equals</c>/<c>GetHashCode</c>
    ///     handlers registered.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown if <paramref name="type" /> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown if <paramref name="kind" /> is the reserved
    ///     <see cref="UnregisteredKind" /> sentinel.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown if <paramref name="kind" /> is already mapped to a different
    ///     type.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RegisterKind(byte kind, Type type, bool isInline = false)
    {
        if (kind == 0) return;
        if (kind == UnregisteredKind)
            throw new ArgumentOutOfRangeException(nameof(kind), kind,
                $"Kind {UnregisteredKind} is the reserved UnregisteredKind sentinel and cannot be registered.");
        ArgumentNullException.ThrowIfNull(type);
        var existing = Interlocked.CompareExchange(ref KindTypeMap[kind], type, null);
        if (existing is not null && existing != type)
            throw new InvalidOperationException(
                $"TypedData kind {kind} is already registered to '{existing.FullName}'; " +
                $"cannot register '{type.FullName}' to the same kind. " +
                "Adapter layers must use non-overlapping kind ranges (see SndInlineTypesAttribute StartKind).");
        if (isInline)
            Volatile.Write(ref KindInlineMap[kind], true);
    }

    /// <summary>
    ///     Value equality: same kind, and equal reference values, equal home
    ///     inline bits (with IEEE-754 signed zeros and NaN normalized), or
    ///     adapter-defined value equality for inline adapter structs.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(TypedData other)
    {
        if (_kind != other._kind) return false;
        if (_kind == 0) return true;
        if (_ref is not null || other._ref is not null)
            return Equals(_ref, other._ref);
        if (_kind <= KindMap.MaxHomeKind)
            return CanonicalizeInlineBits(_kind, _inline.Lo) == CanonicalizeInlineBits(other._kind, other._inline.Lo);
        return TypedDataLayeredRegistry.ResolveEquals(this, other)
            ?? (_inline.Lo == other._inline.Lo && _inline.Hi == other._inline.Hi);
    }

    /// <summary>Value equality against another boxed <see cref="TypedData" />.</summary>
    public override bool Equals(object? obj) =>
        obj is TypedData other && Equals(other);

    /// <summary>Combined hash of the kind, inline payload, and reference value.</summary>
    public override int GetHashCode()
    {
        if (_kind == 0)
            return HashCode.Combine((byte)0, 0L, (object?)null);
        if (_ref is not null || _kind <= KindMap.MaxHomeKind)
            return HashCode.Combine(_kind, CanonicalizeInlineBits(_kind, _inline.Lo), _ref);
        if (TypedDataLayeredRegistry.TryResolveGetHashCode(this, out var adapterHash))
            return adapterHash;
        return HashCode.Combine(_kind, _inline.Lo, _inline.Hi);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long CanonicalizeInlineBits(byte kind, long bits)
    {
        if (kind == KindMap.Single)
        {
            var raw = unchecked((int)bits);
            if (raw == int.MinValue)
                return 0;
            if (float.IsNaN(BitConverter.Int32BitsToSingle(raw)))
                return BitConverter.SingleToInt32Bits(float.NaN);
            return bits;
        }

        if (kind == KindMap.Double)
        {
            if (bits == long.MinValue)
                return 0;
            if (double.IsNaN(BitConverter.Int64BitsToDouble(bits)))
                return BitConverter.DoubleToInt64Bits(double.NaN);
            return bits;
        }

        return bits;
    }

    /// <summary>Value equality operator.</summary>
    public static bool operator ==(TypedData left, TypedData right) =>
        left.Equals(right);

    /// <summary>Value inequality operator.</summary>
    public static bool operator !=(TypedData left, TypedData right) =>
        !left.Equals(right);

    /// <summary>Debug-friendly representation: "(Type)value" or "null".</summary>
    public override string ToString()
    {
        if (_kind == 0) return "null";
        var typeName = DataType.Name;
        var data = TypedDataObjectConverter.ToObject(this);
        return data is null ? $"({typeName})null" : $"({typeName}){data}";
    }
}
