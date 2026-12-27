using System;
using Origo.Core.DataSource;
using Origo.Core.Serialization;

namespace Origo.Core.Snd.Metadata;

/// <summary>
///     Registers source-generated <see cref="SndDataModelAttribute" /> types from an assembly
///     into a <see cref="TypeStringMapping" /> and <see cref="DataSourceConverterRegistry" />.
/// </summary>
public interface ISndDataModelRegistrar
{
    /// <summary>
    ///     Registers all generated SND data models owned by this registrar into the supplied
    ///     <paramref name="typeMapping" /> and <paramref name="converterRegistry" />.
    /// </summary>
    /// <param name="typeMapping">The startup type-string mapping to populate.</param>
    /// <param name="converterRegistry">The data-source converter registry to populate.</param>
    void Register(TypeStringMapping typeMapping, DataSourceConverterRegistry converterRegistry);
}

/// <summary>
///     Assembly-level metadata emitted by the Origo source generator to advertise a generated
///     <see cref="ISndDataModelRegistrar" /> implementation for
///     <see cref="SndDataModelRegistration" />.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class SndDataModelRegistrarAttribute : Attribute
{
    /// <summary>
    ///     Initializes the attribute with the generated registrar implementation type.
    /// </summary>
    /// <param name="registrarType">
    ///     Concrete type implementing <see cref="ISndDataModelRegistrar" /> with a parameterless
    ///     constructor.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="registrarType" /> is null.
    /// </exception>
    public SndDataModelRegistrarAttribute(Type registrarType)
    {
        ArgumentNullException.ThrowIfNull(registrarType);
        RegistrarType = registrarType;
    }

    /// <summary>The generated registrar implementation type.</summary>
    public Type RegistrarType { get; }
}
