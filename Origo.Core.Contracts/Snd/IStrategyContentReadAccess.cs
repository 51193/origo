using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.DataSource;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Snd;

/// <summary>
///     Read-only content access for strategy hooks: static resource reads and
///     template cloning. Static resource writes are host/tooling work and are
///     not exposed to strategies.
/// </summary>
public interface IStrategyContentReadAccess
{
    /// <summary>Read a file and parse it as a DataSourceNode tree. Suffix auto-routes the codec.</summary>
    DataSourceNode ReadFile(string path);

    /// <summary>Check whether a file exists.</summary>
    bool FileExists(string path);

    /// <summary>Read a file and deserialize it as a strongly-typed object via registered converters.</summary>
    T ReadObject<T>(string path);

    /// <summary>Checks whether a template with the given key is currently loaded.</summary>
    bool HasTemplate(string templateKey);

    /// <summary>Clone a template and optionally override the name, for batch entity creation.</summary>
    SndMetaData CloneTemplate(string templateKey, string? overrideName = null);

    /// <summary>
    ///     Attempts to clone a loaded template by key without throwing when the
    ///     template map is unloaded or the key does not exist.
    /// </summary>
    bool TryCloneTemplate(string templateKey, [NotNullWhen(true)] out SndMetaData? metaData);

    /// <summary>
    ///     Attempts to clone a loaded template by key and optionally override
    ///     the entity name, returning <c>false</c> when unavailable.
    /// </summary>
    bool TryCloneTemplate(string templateKey, string? overrideName, [NotNullWhen(true)] out SndMetaData? metaData);

    /// <summary>
    ///     Resolves a JSON array into entity metadata, expanding template
    ///     shorthand entries. Pair with <c>ISessionRun.SpawnMany</c>.
    /// </summary>
    IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root);

    /// <summary>Reads a JSON array file and resolves it into entity metadata.</summary>
    IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath);
}
