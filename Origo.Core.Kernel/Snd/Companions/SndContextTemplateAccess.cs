using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Snd.Companions;

/// <summary>Template loading, cloning, and entity-list resolution for <see cref="SndContext" />.</summary>
internal sealed class SndContextTemplateAccess(SndContext owner) : ISndTemplateAccess
{
    /// <inheritdoc/>
    public bool HasTemplate(string templateKey) =>
        owner.Runtime.SndWorld.HasTemplate(templateKey);

    /// <inheritdoc/>
    public SndMetaData CloneTemplate(string templateKey, string? overrideName = null)
    {
        var cloned = owner.Runtime.SndWorld.ResolveTemplate(templateKey);
        if (!string.IsNullOrWhiteSpace(overrideName))
            cloned.Name = overrideName;
        return cloned;
    }

    /// <inheritdoc/>
    public bool TryCloneTemplate(string templateKey, [NotNullWhen(true)] out SndMetaData? metaData) =>
        TryCloneTemplate(templateKey, null, out metaData);

    /// <inheritdoc/>
    public bool TryCloneTemplate(string templateKey, string? overrideName, [NotNullWhen(true)] out SndMetaData? metaData)
    {
        if (!owner.Runtime.SndWorld.TryResolveTemplate(templateKey, out var cloned))
        {
            metaData = null;
            return false;
        }

        if (!string.IsNullOrWhiteSpace(overrideName))
            cloned.Name = overrideName;
        metaData = cloned;
        return true;
    }

    /// <inheritdoc/>
    public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return owner.Runtime.SndWorld.ResolveMetaListFromJsonArray(root);
    }

    /// <inheritdoc/>
    public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        using var root = owner.DataSourceIo.ReadTree(filePath);
        return owner.Runtime.SndWorld.ResolveMetaListFromJsonArray(root);
    }

    /// <inheritdoc/>
    public void LoadTemplates(string mapFilePath) =>
        owner.Runtime.SndWorld.LoadTemplates(mapFilePath, owner.Runtime.Logger);

    /// <inheritdoc/>
    public void LoadSceneAliases(string mapFilePath) =>
        owner.Runtime.SndWorld.LoadSceneAliases(mapFilePath, owner.Runtime.Logger);
}
