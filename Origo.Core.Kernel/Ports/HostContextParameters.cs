#pragma warning disable IDE0130 // Intentional: kernel ports are required to live in the Origo.Core.Kernel.Ports namespace.
using System;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.DataSource;
using Origo.Core.Runtime;
using Origo.Core.Snd;

namespace Origo.Core.Kernel.Ports;

/// <summary>
///     Single construction path for the SND context parameters shared by the
///     Core shell host and the Godot adapter host.
/// </summary>
internal static class HostContextParameters
{
    /// <summary>Creates the SND context parameters from host options.</summary>
    /// <param name="runtime">Runtime the context drives.</param>
    /// <param name="dataSourceIo">Data-source I/O gateway for the context.</param>
    /// <param name="metaAccess">File metadata access for the save system.</param>
    /// <param name="pathResolver">Path resolver for save paths.</param>
    /// <param name="options">Host options to project.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options" /> is null.</exception>
    internal static SndContextParameters Create(
        OrigoRuntime runtime,
        IDataSourceIoGateway dataSourceIo,
        IFileMetaAccess metaAccess,
        IPathResolver pathResolver,
        OrigoHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new SndContextParameters(
            runtime,
            dataSourceIo,
            metaAccess,
            pathResolver,
            options.SaveRootPath,
            options.InitialSaveRootPath,
            options.EntryConfigPath)
        {
            AutoDiscoverStrategies = options.AutoDiscoverStrategies,
            DiscoverySkipPrefixes = options.DiscoverySkipPrefixes,
            AdditionalDiscoveryAssemblies = options.AdditionalDiscoveryAssemblies,
            SceneAliasMapPath = options.SceneAliasMapPath,
            SndTemplateMapPath = options.SndTemplateMapPath,
            ConfigureConverters = options.ConfigureConverters,
        };
    }
}

#pragma warning restore IDE0130
