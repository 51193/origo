using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Origo.Core.DataSource;

/// <summary>
///     A single node in the data source tree, supporting lazy expansion.
///     Implements <see cref="IDisposable" /> to explicitly release resources held by the node tree
///     (child nodes, lazy expansion closures, etc.), preventing large node trees from continuing
///     to occupy memory when no longer needed.
/// </summary>
public sealed class DataSourceNode : IDisposable
{
    // Canonical hashing must reject unpaired UTF-16 surrogates instead of
    // letting a replacement-fallback encoder collapse them into U+FFFD: that
    // collapse would make distinct node trees hash-equal and hide real content
    // changes from the save idempotency check.
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private List<DataSourceNode>? _arrayChildren;
    private Dictionary<string, DataSourceNode>? _objectChildren;
    private List<string>? _orderedKeys;
    private bool _disposed;
    private bool _expanded;
    private Func<string, DataSourceNode>? _expander;

    private DataSourceNodeKind _kind;

    // Lazy loading support
    private string? _rawText;
    private string? _value;

    private DataSourceNode(DataSourceNodeKind kind, string? value = null)
    {
        _kind = kind;
        _value = value;
        _expanded = true;
    }

    private DataSourceNode(string rawText, Func<string, DataSourceNode> expander)
    {
        _rawText = rawText;
        _expander = expander;
        _expanded = false;
    }

    /// <summary>
    ///     The node kind. Triggers lazy expansion on access.
    /// </summary>
    public DataSourceNodeKind Kind
    {
        get
        {
            EnsureExpanded();
            return _kind;
        }
    }

    /// <summary>True when the node is a null (Nil) node.</summary>
    public bool IsNull
    {
        get
        {
            EnsureExpanded();
            return _kind == DataSourceNodeKind.Null;
        }
    }

    // ── Object access ──

    /// <summary>Gets a child node by key on a map node.</summary>
    /// <exception cref="KeyNotFoundException">Thrown when the key is absent.</exception>
    public DataSourceNode this[string key]
    {
        get
        {
            EnsureExpanded();
            ArgumentNullException.ThrowIfNull(key);
            ThrowIfNotKind(DataSourceNodeKind.Map, "index by key on");
            if (_objectChildren is not null && _objectChildren.TryGetValue(key, out var child))
                return child;
            throw new KeyNotFoundException($"Key '{key}' not found in DataSourceNode.");
        }
    }

    /// <summary>
    ///     Enumerates the keys of a map node through a read-only view; the
    ///     underlying key storage is not exposed for mutation.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when this node is not a map.</exception>
    public IEnumerable<string> Keys
    {
        get
        {
            EnsureExpanded();
            if (_kind != DataSourceNodeKind.Map)
                throw new InvalidOperationException(
                    $"Cannot enumerate keys of a {_kind} DataSourceNode; expected Map.");
            return _orderedKeys is null ? [] : _orderedKeys.AsReadOnly();
        }
    }

    // ── Array access ──

    /// <summary>Gets a child node by index on an array node.</summary>
    public DataSourceNode this[int index]
    {
        get
        {
            EnsureExpanded();
            ThrowIfNotKind(DataSourceNodeKind.Array, "index by integer on");
            if (_arrayChildren is null)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _arrayChildren[index];
        }
    }

    /// <summary>Gets the element count of an array node.</summary>
    /// <exception cref="InvalidOperationException">Thrown when this node is not an array.</exception>
    public int Count
    {
        get
        {
            EnsureExpanded();
            ThrowIfNotKind(DataSourceNodeKind.Array, "count elements of");
            return _arrayChildren?.Count ?? 0;
        }
    }

    /// <summary>
    ///     Enumerates the child nodes of an array node through a read-only
    ///     view; the underlying child storage is not exposed for mutation.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when this node is not an array.</exception>
    public IEnumerable<DataSourceNode> Elements
    {
        get
        {
            EnsureExpanded();
            ThrowIfNotKind(DataSourceNodeKind.Array, "enumerate elements of");
            return _arrayChildren is null ? [] : _arrayChildren.AsReadOnly();
        }
    }

    /// <summary>
    ///     Releases resources held by this node and all its child nodes.
    ///     After disposal, any access operation will throw <see cref="ObjectDisposedException" />.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;

        if (_arrayChildren is null && _objectChildren is null)
        {
            _disposed = true;
            _rawText = null;
            _expander = null;
            _value = null;
            return;
        }

        var stack = new Stack<DataSourceNode>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node._disposed) continue;
            node._disposed = true;

            if (node._arrayChildren is not null)
            {
                foreach (var child in node._arrayChildren)
                    stack.Push(child);
                node._arrayChildren.Clear();
                node._arrayChildren = null;
            }

            if (node._objectChildren is not null)
            {
                foreach (var child in node._objectChildren.Values)
                    stack.Push(child);
                node._objectChildren.Clear();
                node._objectChildren = null;
            }

            node._orderedKeys?.Clear();
            node._orderedKeys = null;

            node._rawText = null;
            node._expander = null;
            node._value = null;
        }
    }

    /// <summary>Attempts to get a child node by key; returns false when the key is absent.</summary>
    /// <exception cref="InvalidOperationException">Thrown when this node is not a map.</exception>
    public bool TryGetValue(string key, [NotNullWhen(true)] out DataSourceNode? node)
    {
        EnsureExpanded();
        ArgumentNullException.ThrowIfNull(key);
        ThrowIfNotKind(DataSourceNodeKind.Map, "look up keys on");
        if (_objectChildren is null)
        {
            node = null;
            return false;
        }

        return _objectChildren.TryGetValue(key, out node);
    }

    /// <summary>Checks whether a map node contains the given key.</summary>
    /// <exception cref="InvalidOperationException">Thrown when this node is not a map.</exception>
    public bool ContainsKey(string key)
    {
        EnsureExpanded();
        ArgumentNullException.ThrowIfNull(key);
        ThrowIfNotKind(DataSourceNodeKind.Map, "check keys on");
        return _objectChildren is not null && _objectChildren.ContainsKey(key);
    }

    // ── Value access ──

    /// <summary>Gets the raw string value of a text/number/bool/null node.</summary>
    /// <exception cref="InvalidOperationException">Thrown when the node is a map or array.</exception>
    public string AsString()
    {
        EnsureExpanded();
        if (_kind is DataSourceNodeKind.Map or DataSourceNodeKind.Array)
            throw new InvalidOperationException(
                $"Cannot get string value from a {_kind} DataSourceNode.");
        return _value ?? string.Empty;
    }

    /// <summary>Gets the single character stored in a text node.</summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the node is not a text node, or when its value is not a single character.
    /// </exception>
    public char AsChar()
    {
        EnsureExpanded();
        if (_kind != DataSourceNodeKind.Text)
        {
            throw new InvalidOperationException(
                $"Cannot get char value from a {_kind} DataSourceNode; expected a single-character Text node.");
        }
        if (_value is null || _value.Length != 1)
            throw new InvalidOperationException(
                $"Cannot get char value from a Text DataSourceNode of length {_value?.Length ?? 0}; expected length 1.");
        return _value[0];
    }

    /// <summary>
    ///     Generic typed value accessor. Supported types: <see cref="string" />,
    ///     <see cref="byte" />, <see cref="sbyte" />, <see cref="short" />,
    ///     <see cref="ushort" />, <see cref="int" />, <see cref="uint" />,
    ///     <see cref="long" />, <see cref="ulong" />, <see cref="float" />,
    ///     <see cref="double" />, <see cref="decimal" />, <see cref="char" />,
    ///     <see cref="bool" />.
    ///     For complex types (arrays, domain objects), use
    ///     <see cref="DataSourceConverterRegistry.Read{T}" />.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the node carries no value, or when a floating-point
    ///     literal parses to a non-finite value (a JSON number literal such as
    ///     <c>1e999</c> overflows the target type; JSON has no NaN or infinity
    ///     literal). The stored raw text is preserved verbatim and number nodes
    ///     are encoded verbatim, so the overflow surfaces only in
    ///     <c>As&lt;float&gt;</c>/<c>As&lt;double&gt;</c> reads (integer and
    ///     decimal reads report their own parse/overflow exceptions).
    /// </exception>
    /// <exception cref="FormatException">
    ///     Thrown when the stored raw text is not a valid literal for
    ///     <typeparamref name="T" />. Numeric reads parse the stored raw text
    ///     regardless of the node kind, so a numeric text node parses and only
    ///     non-numeric text (including a numeric read from a bool node, or
    ///     <c>As&lt;int&gt;</c> on <c>"3.14"</c>) throws.
    /// </exception>
    /// <exception cref="OverflowException">
    ///     Thrown when the stored integer literal does not fit the requested
    ///     integer type.
    /// </exception>
    /// <exception cref="NotSupportedException">
    ///     Thrown when <typeparamref name="T" /> is not one of the supported
    ///     primitive types.
    /// </exception>
    public T As<T>()
    {
        EnsureExpanded();

        if (typeof(T) == typeof(string))
            return (T)(object)AsString();

        if (typeof(T) == typeof(char))
            return (T)(object)AsChar();

        ThrowIfValueMissing();

        if (typeof(T) == typeof(byte)) return (T)(object)byte.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(sbyte)) return (T)(object)sbyte.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(short)) return (T)(object)short.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(ushort)) return (T)(object)ushort.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(int)) return (T)(object)int.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(uint)) return (T)(object)uint.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(long)) return (T)(object)long.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(ulong)) return (T)(object)ulong.Parse(_value!, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(float)) return (T)(object)ParseFiniteSingle(_value!);
        if (typeof(T) == typeof(double)) return (T)(object)ParseFiniteDouble(_value!);
        if (typeof(T) == typeof(decimal)) return (T)(object)decimal.Parse(_value!, _strictFloatNumberStyles, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(bool)) return (T)(object)bool.Parse(_value!);

        throw new NotSupportedException(
            $"As<{typeof(T).Name}> is not supported. " +
            "Only primitive types are supported. " +
            "For complex types, use DataSourceConverterRegistry.Read<T>.");
    }

    private const NumberStyles _strictFloatNumberStyles =
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    /// <summary>
    ///     Parses a stored floating-point literal and rejects non-finite
    ///     results. <c>float.Parse</c> returns
    ///     ±infinity for an overflowing literal instead of throwing, while JSON
    ///     has no NaN or infinity literal; accepting the value here would
    ///     silently propagate a value that the save writer rejects.
    /// </summary>
    private static float ParseFiniteSingle(string value)
    {
        var parsed = float.Parse(value, _strictFloatNumberStyles, CultureInfo.InvariantCulture);
        return float.IsFinite(parsed)
            ? parsed
            : throw new InvalidOperationException(
                $"Cannot parse value '{value}' as Single: the literal overflows the type " +
                "and JSON number nodes cannot represent a non-finite value.");
    }

    /// <summary>Double counterpart of <see cref="ParseFiniteSingle" />.</summary>
    private static double ParseFiniteDouble(string value)
    {
        var parsed = double.Parse(value, _strictFloatNumberStyles, CultureInfo.InvariantCulture);
        return double.IsFinite(parsed)
            ? parsed
            : throw new InvalidOperationException(
                $"Cannot parse value '{value}' as Double: the literal overflows the type " +
                "and JSON number nodes cannot represent a non-finite value.");
    }

    private static bool IsValidJsonNumberLiteral(string value)
    {
        if (value.Length == 0)
            return false;

        var index = 0;
        if (value[index] == '-')
        {
            index++;
            if (index >= value.Length)
                return false;
        }

        if (value[index] == '0')
        {
            index++;
            if (index < value.Length && value[index] is >= '0' and <= '9')
                return false;
        }
        else if (value[index] is >= '1' and <= '9')
        {
            do
            {
                index++;
            } while (index < value.Length && value[index] is >= '0' and <= '9');
        }
        else
        {
            return false;
        }

        if (index < value.Length && value[index] == '.')
        {
            index++;
            if (index >= value.Length || value[index] is not (>= '0' and <= '9'))
                return false;
            do
            {
                index++;
            } while (index < value.Length && value[index] is >= '0' and <= '9');
        }

        if (index < value.Length && value[index] is 'e' or 'E')
        {
            index++;
            if (index < value.Length && value[index] is '+' or '-')
                index++;
            if (index >= value.Length || value[index] is not (>= '0' and <= '9'))
                return false;
            do
            {
                index++;
            } while (index < value.Length && value[index] is >= '0' and <= '9');
        }

        return index == value.Length;
    }

    private void ThrowIfNotKind(DataSourceNodeKind expected, string operation)
    {
        if (_kind != expected)
            throw new InvalidOperationException(
                $"Cannot {operation} a {_kind} DataSourceNode; expected {expected}.");
    }

    private void ThrowIfValueMissing()
    {
        if (_value is null)
            throw new InvalidOperationException(
                $"Cannot parse value of DataSourceNode (Kind={Kind}): node resolved to null.");
    }

    /// <summary>
    ///     Computes the SHA-256 hash of the entire node tree (lowercase hexadecimal).
    ///     Used for write idempotency verification — the same data tree produces the same hash.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the graph contains a cycle, or when a map key or text
    ///     value contains an unpaired UTF-16 surrogate. The canonical text
    ///     cannot be encoded losslessly in that case (a replacement-fallback
    ///     encoder would collapse distinct strings into U+FFFD), so hashing it
    ///     would let two different trees share one digest.
    /// </exception>
    public string ComputeSha256Hash()
    {
        EnsureExpanded();
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        StreamCanonicalTo(sha);
        var hash = sha.GetHashAndReset();
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    // ── Builder methods ──

    /// <summary>Adds a child under the given key on a map node and returns this node.</summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when this node is not a map: children added to a scalar node
    ///     would be silently dropped by every codec (encode only visits
    ///     Map/Array children).
    /// </exception>
    public DataSourceNode Add(string key, DataSourceNode child)
    {
        EnsureExpanded();
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(child);
        child.EnsureNotDisposed();
        if (_kind != DataSourceNodeKind.Map)
            throw new InvalidOperationException(
                $"Cannot add a child to a {_kind} DataSourceNode: children are " +
                "only representable on Map nodes. Use CreateObject() for object " +
                "trees or the single-argument Add overload on array nodes.");
        _objectChildren ??= new Dictionary<string, DataSourceNode>(StringComparer.Ordinal);
        _orderedKeys ??= [];
        if (!_objectChildren.ContainsKey(key))
            _orderedKeys.Add(key);
        _objectChildren[key] = child;
        return this;
    }

    /// <summary>Appends a child to an array node and returns this node.</summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when this node is not an array: children added to a scalar
    ///     node would be silently dropped by every codec (encode only visits
    ///     Map/Array children).
    /// </exception>
    public DataSourceNode Add(DataSourceNode child)
    {
        EnsureExpanded();
        ArgumentNullException.ThrowIfNull(child);
        child.EnsureNotDisposed();
        if (_kind != DataSourceNodeKind.Array)
            throw new InvalidOperationException(
                $"Cannot append a child to a {_kind} DataSourceNode: children are " +
                "only representable on Array nodes. Use CreateArray() for array " +
                "trees or the keyed Add overload on map nodes.");
        _arrayChildren ??= [];
        _arrayChildren.Add(child);
        return this;
    }

    // ── Factory methods ──

    /// <summary>Creates an empty map (object) node.</summary>
    public static DataSourceNode CreateObject() => new(DataSourceNodeKind.Map);

    /// <summary>Creates an empty array node.</summary>
    public static DataSourceNode CreateArray() => new(DataSourceNodeKind.Array);

    /// <summary>Creates a text node carrying the given string value.</summary>
    public static DataSourceNode CreateString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new DataSourceNode(DataSourceNodeKind.Text, value);
    }

    /// <summary>
    ///     Creates a number node from its invariant-culture string
    ///     representation. The value must be a valid JSON number literal:
    ///     number nodes are encoded verbatim into JSON, and an invalid
    ///     literal would produce non-portable output or fail later at
    ///     encode time.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value" /> is not a valid JSON number literal.</exception>
    public static DataSourceNode CreateNumber(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!IsValidJsonNumberLiteral(value))
            throw new ArgumentException(
                $"'{value}' is not a valid JSON number literal. Number nodes are encoded " +
                "verbatim into JSON and must follow the JSON number grammar.",
                nameof(value));
        return new DataSourceNode(DataSourceNodeKind.Number, value);
    }

    /// <summary>Creates a number node from an <see cref="int" /> value.</summary>
    public static DataSourceNode CreateNumber(int value) =>
        new(DataSourceNodeKind.Number, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Creates a number node from a <see cref="long" /> value.</summary>
    public static DataSourceNode CreateNumber(long value) =>
        new(DataSourceNodeKind.Number, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    ///     Creates a number node from a <see cref="float" /> value. Non-finite
    ///     values are rejected because JSON has no representation for NaN or
    ///     infinity.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value" /> is NaN or infinity.</exception>
    public static DataSourceNode CreateNumber(float value)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), value,
                "Number node values must be finite; JSON has no NaN or infinity literal.");
        return CreateNumber(value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     Creates a number node from a <see cref="double" /> value. Non-finite
    ///     values are rejected because JSON has no representation for NaN or
    ///     infinity.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value" /> is NaN or infinity.</exception>
    public static DataSourceNode CreateNumber(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), value,
                "Number node values must be finite; JSON has no NaN or infinity literal.");
        return CreateNumber(value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Creates a boolean node.</summary>
    public static DataSourceNode CreateBoolean(bool value) => new(DataSourceNodeKind.Bool, value ? "true" : "false");

    /// <summary>Creates a null node.</summary>
    public static DataSourceNode CreateNull() => new(DataSourceNodeKind.Null);

    /// <summary>
    ///     Creates a lazy-expansion node, for internal codec use only.
    /// </summary>
    internal static DataSourceNode CreateLazy(string rawText, Func<string, DataSourceNode> expander) =>
        new(rawText, expander);

    // ── Private ──

    private void EnsureNotDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private void StreamCanonicalTo(IncrementalHash sha)
    {
        // Iterative pre-order traversal streaming canonical UTF-8 bytes
        // directly into SHA-256. This produces the exact same canonical byte
        // stream as materializing the string, while keeping time O(N) and
        // live memory O(depth) even on 10k-deep trees.
        var active = new HashSet<DataSourceNode>();
        var stack = new Stack<CanonicalFrame>();
        stack.Push(CanonicalFrame.Enter(this));

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.IsExit)
            {
                if (frame.Token is not null)
                    AppendCanonicalUtf8(sha, frame.Token);
                active.Remove(frame.Node!);
                continue;
            }

            if (frame.Token is not null)
            {
                AppendCanonicalUtf8(sha, frame.Token);
                continue;
            }

            var node = frame.Node!;
            if (!active.Add(node))
                throw new InvalidOperationException(
                    "DataSourceNode graph contains a cycle; a node tree must be acyclic. " +
                    "Cycle detection stops canonical hashing instead of looping or overflowing.");

            node.EnsureExpanded();
            switch (node._kind)
            {
                case DataSourceNodeKind.Map:
                    if (node._orderedKeys is { Count: > 0 } && node._objectChildren is not null)
                    {
                        var sortedKeys = new string[node._orderedKeys.Count];
                        node._orderedKeys.CopyTo(sortedKeys);
                        Array.Sort(sortedKeys, StringComparer.Ordinal);

                        AppendCanonicalUtf8(sha, "O{");
                        stack.Push(CanonicalFrame.Exit(node, "}"));
                        for (var i = sortedKeys.Length - 1; i >= 0; i--)
                        {
                            var key = sortedKeys[i];
                            Utf16Text.ThrowIfNotWellFormed(key, "DataSourceNode canonical text");
                            stack.Push(CanonicalFrame.Enter(node._objectChildren[key]));
                            stack.Push(CanonicalFrame.Emit(
                                (i > 0 ? "," : string.Empty) + EscapeCanonicalKey(key) + "="));
                        }
                    }
                    else
                    {
                        AppendCanonicalUtf8(sha, "O{}");
                        active.Remove(node);
                    }
                    break;

                case DataSourceNodeKind.Array:
                    if (node._arrayChildren is { Count: > 0 })
                    {
                        AppendCanonicalUtf8(sha, "A[");
                        stack.Push(CanonicalFrame.Exit(node, "]"));
                        for (var i = node._arrayChildren.Count - 1; i >= 0; i--)
                        {
                            stack.Push(CanonicalFrame.Enter(node._arrayChildren[i]));
                            if (i > 0)
                                stack.Push(CanonicalFrame.Emit(","));
                        }
                    }
                    else
                    {
                        AppendCanonicalUtf8(sha, "A[]");
                        active.Remove(node);
                    }
                    break;

                case DataSourceNodeKind.Text:
                    if (node._value is not null)
                        Utf16Text.ThrowIfNotWellFormed(node._value, "DataSourceNode canonical text");
                    AppendCanonicalUtf8(sha, "S\"");
                    AppendCanonicalUtf8(sha, EscapeCanonical(node._value));
                    AppendCanonicalUtf8(sha, "\"");
                    active.Remove(node);
                    break;

                case DataSourceNodeKind.Number:
                    AppendCanonicalUtf8(sha, "N");
                    if (node._value is not null)
                        AppendCanonicalUtf8(sha, node._value);
                    active.Remove(node);
                    break;

                case DataSourceNodeKind.Bool:
                    AppendCanonicalUtf8(sha, "B");
                    if (node._value is not null)
                        AppendCanonicalUtf8(sha, node._value);
                    active.Remove(node);
                    break;

                case DataSourceNodeKind.Null:
                default:
                    AppendCanonicalUtf8(sha, "X");
                    active.Remove(node);
                    break;
            }
        }
    }

    private static void AppendCanonicalUtf8(IncrementalHash sha, string text)
    {
        if (text.Length == 0)
            return;

        var maxBytes = _strictUtf8.GetMaxByteCount(text.Length);
        if (maxBytes <= 512)
        {
            Span<byte> buffer = stackalloc byte[maxBytes];
            var written = _strictUtf8.GetBytes(text, buffer);
            sha.AppendData(buffer[..written]);
            return;
        }

        sha.AppendData(_strictUtf8.GetBytes(text));
    }

    private readonly struct CanonicalFrame(DataSourceNode? node, string? token, bool isExit)
    {
        public DataSourceNode? Node { get; } = node;
        public string? Token { get; } = token;
        public bool IsExit { get; } = isExit;

        public static CanonicalFrame Enter(DataSourceNode node) => new(node, null, false);
        public static CanonicalFrame Exit(DataSourceNode node, string closingToken) => new(node, closingToken, true);
        public static CanonicalFrame Emit(string token) => new(null, token, false);
    }

    private static string EscapeCanonical(string? value)
    {
        if (value is null) return string.Empty;
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    // Map keys are embedded raw into the canonical encoding between structural
    // delimiters; escaping the delimiters and quote/backslash keeps the encoding
    // unambiguous for keys containing any of those characters (an unescaped
    // `=`, `,`, `{`, `}`, `[`, `]`, `"`, or `\` in a key could otherwise blend
    // into the surrounding structure).
    private static string EscapeCanonicalKey(string key)
    {
        var sb = new StringBuilder(key.Length + 8);
        foreach (var ch in key)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '=': sb.Append("\\="); break;
                case ',': sb.Append("\\,"); break;
                case '{': sb.Append("\\{"); break;
                case '}': sb.Append("\\}"); break;
                case '[': sb.Append("\\["); break;
                case ']': sb.Append("\\]"); break;
                default: sb.Append(ch); break;
            }
        }

        return sb.ToString();
    }

    private void EnsureExpanded()
    {
        EnsureNotDisposed();

        if (_expanded)
            return;

        if (_expander is null || _rawText is null)
            throw new InvalidOperationException(
                "DataSourceNode cannot be expanded: this node was not created as a lazy node (CreateLazy).");
        // Expand first, then mark as expanded. If the expander throws,
        // the node stays in the lazy state and can be retried or disposed safely.
        var expanded = _expander(_rawText)
            ?? throw new InvalidOperationException("Lazy DataSourceNode expander returned null.");
        if (ReferenceEquals(expanded, this))
            throw new InvalidOperationException("Lazy DataSourceNode expander cannot return the same node instance.");
        expanded.EnsureExpanded();
        List<string>? nextOrderedKeys = null;
        Dictionary<string, DataSourceNode>? nextObjectChildren = null;
        if (expanded._orderedKeys is { Count: > 0 } && expanded._objectChildren is not null)
        {
            nextOrderedKeys = new List<string>(expanded._orderedKeys.Count);
            nextObjectChildren =
                new Dictionary<string, DataSourceNode>(expanded._orderedKeys.Count, StringComparer.Ordinal);
            foreach (var key in expanded._orderedKeys)
            {
                nextObjectChildren[key] = expanded._objectChildren[key];
                nextOrderedKeys.Add(key);
            }
        }

        List<DataSourceNode>? nextArrayChildren = null;
        if (expanded._arrayChildren is { Count: > 0 })
            nextArrayChildren = [.. expanded._arrayChildren];

        _kind = expanded._kind;
        _value = expanded._value;
        _objectChildren = nextObjectChildren;
        _orderedKeys = nextOrderedKeys;
        _arrayChildren = nextArrayChildren;

        // Mark expanded only after all state has been committed successfully.
        _expanded = true;

        // Release references for GC
        _rawText = null;
        _expander = null;
    }
}

/// <summary>
///     UTF-16 well-formedness guard shared by the canonical hashing of
///     <see cref="DataSourceNode" /> and the kernel text codecs. JSON strings
///     and the line-based <c>.map</c> format cannot round-trip an unpaired
///     surrogate: the BCL encoders replace it with U+FFFD, so a save would
///     silently persist a different value (and two distinct trees would hash
///     equally). Callers reject the text before encoding/hashing it.
/// </summary>
internal static class Utf16Text
{
    /// <summary>
    ///     Returns true when the string contains no unpaired UTF-16 surrogate
    ///     (high surrogate must be followed by a low surrogate, and vice versa).
    /// </summary>
    internal static bool IsWellFormed(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (!char.IsSurrogate(character))
                continue;
            if (char.IsHighSurrogate(character)
                && index + 1 < value.Length
                && char.IsLowSurrogate(value[index + 1]))
            {
                index++;
                continue;
            }

            return false;
        }

        return true;
    }

    /// <summary>
    ///     Throws an actionable <see cref="InvalidOperationException" /> when
    ///     the string is not well-formed UTF-16; <paramref name="context" />
    ///     names the value being validated (for example the file operation).
    /// </summary>
    internal static void ThrowIfNotWellFormed(string value, string context)
    {
        if (IsWellFormed(value))
            return;

        throw new InvalidOperationException(
            $"{context} contains an unpaired UTF-16 surrogate. The value cannot be " +
            "encoded losslessly; split or repair the text instead of writing a " +
            "replacement character.");
    }
}
