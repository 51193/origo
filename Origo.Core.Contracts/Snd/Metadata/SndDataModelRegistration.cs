using System;
using System.Collections.Generic;
using System.Reflection;
using Origo.Core.DataSource;
using Origo.Core.Serialization;

namespace Origo.Core.Snd.Metadata;

/// <summary>
///     Registers source-generated <see cref="SndDataModelAttribute" /> models discovered via
///     <see cref="SndDataModelRegistrarAttribute" /> into startup serialization registries.
/// </summary>
public static class SndDataModelRegistration
{
    /// <summary>
    ///     Invokes every <see cref="ISndDataModelRegistrar" /> advertised on
    ///     <paramref name="assembly" /> to register its generated SND data models.
    /// </summary>
    /// <param name="assembly">The assembly containing <see cref="SndDataModelAttribute" /> models.</param>
    /// <param name="typeMapping">The target <see cref="TypeStringMapping" />.</param>
    /// <param name="converterRegistry">The target <see cref="DataSourceConverterRegistry" />.</param>
    /// <returns>The number of registrars invoked for <paramref name="assembly" />.</returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when an advertised registrar type does not implement
    ///     <see cref="ISndDataModelRegistrar" /> or cannot be instantiated with a parameterless
    ///     constructor.
    /// </exception>
    public static int RegisterFromAssembly(
        Assembly assembly,
        TypeStringMapping typeMapping,
        DataSourceConverterRegistry converterRegistry)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(typeMapping);
        ArgumentNullException.ThrowIfNull(converterRegistry);

        var count = 0;
        foreach (var attribute in assembly.GetCustomAttributes<SndDataModelRegistrarAttribute>())
        {
            var registrarType = attribute.RegistrarType;
            if (!typeof(ISndDataModelRegistrar).IsAssignableFrom(registrarType)
                || registrarType.IsAbstract
                || registrarType.ContainsGenericParameters)
                throw new InvalidOperationException(
                    $"Assembly '{assembly.GetName().Name}' advertises SndDataModel registrar " +
                    $"'{registrarType.FullName}', which does not implement {nameof(ISndDataModelRegistrar)} " +
                    "as a concrete type.");

            ISndDataModelRegistrar registrar;
            try
            {
                registrar = (ISndDataModelRegistrar)(Activator.CreateInstance(registrarType, nonPublic: true)
                    ?? throw new InvalidOperationException(
                        $"Failed to instantiate SndDataModel registrar '{registrarType.FullName}'."));
            }
            catch (MissingMethodException ex)
            {
                throw new InvalidOperationException(
                    $"SndDataModel registrar '{registrarType.FullName}' must declare a parameterless constructor.",
                    ex);
            }

            registrar.Register(typeMapping, converterRegistry);
            count++;
        }

        return count;
    }

    /// <summary>
    ///     Invokes every <see cref="ISndDataModelRegistrar" /> advertised across
    ///     <paramref name="assemblies" /> (deduplicated by assembly reference).
    /// </summary>
    /// <param name="assemblies">The assemblies to register models from.</param>
    /// <param name="typeMapping">The target <see cref="TypeStringMapping" />.</param>
    /// <param name="converterRegistry">The target <see cref="DataSourceConverterRegistry" />.</param>
    /// <returns>The total number of registrars invoked.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when any argument or element in <paramref name="assemblies" /> is null.
    /// </exception>
    public static int RegisterFromAssemblies(
        IEnumerable<Assembly> assemblies,
        TypeStringMapping typeMapping,
        DataSourceConverterRegistry converterRegistry)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        ArgumentNullException.ThrowIfNull(typeMapping);
        ArgumentNullException.ThrowIfNull(converterRegistry);

        var seen = new HashSet<Assembly>();
        var total = 0;
        foreach (var assembly in assemblies)
        {
            ArgumentNullException.ThrowIfNull(assembly);
            if (!seen.Add(assembly))
                continue;

            total += RegisterFromAssembly(assembly, typeMapping, converterRegistry);
        }

        return total;
    }
}
