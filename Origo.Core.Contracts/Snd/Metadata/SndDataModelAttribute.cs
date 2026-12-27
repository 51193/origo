using System;

namespace Origo.Core.Snd.Metadata;

/// <summary>
///     Marks a deeply immutable <see langword="sealed" /> <see langword="partial" />
///     <see langword="record" /> (class or <see langword="readonly" /> struct) as a persistent
///     SND data model. The Origo source generator validates deep immutability at compile time,
///     generates value-equality overrides for immutable collection members, emits a
///     <see cref="DataSource.DataSourceConverter{T}" /> over
///     <see cref="DataSource.DataSourceNode" />, and emits an assembly-level registrar for
///     <see cref="SndDataModelRegistration" />.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class SndDataModelAttribute : Attribute
{
    /// <summary>
    ///     Initializes the attribute with the stable serialized type name stored in
    ///     <see cref="TypedData" /> save payloads.
    /// </summary>
    /// <param name="typeName">
    ///     Non-empty stable type identifier registered in
    ///     <see cref="Serialization.TypeStringMapping" /> (for example, <c>"match3.arsenal"</c>).
    /// </param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="typeName" /> is null, empty, or whitespace.
    /// </exception>
    public SndDataModelAttribute(string typeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        TypeName = typeName;
    }

    /// <summary>
    ///     The stable type name registered in <see cref="Serialization.TypeStringMapping" />.
    /// </summary>
    public string TypeName { get; }
}
