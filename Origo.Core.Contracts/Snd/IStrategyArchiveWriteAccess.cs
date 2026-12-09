using Origo.Core.DataSource;

namespace Origo.Core.Snd;

/// <summary>
///     Writable save-scoped archive access for <c>BeforeSave</c> hooks. It
///     extends the read-only <see cref="IStrategyArchiveReadAccess" /> so a
///     read helper can be shared across hook phases, while writes and deletes
///     are accepted only while a <c>BeforeSave</c> hook is executing.
/// </summary>
public interface IStrategyArchiveWriteAccess : IStrategyArchiveReadAccess
{
    /// <summary>Serialize a DataSourceNode tree to a file in the save's extra/ subdirectory.</summary>
    void WriteFile(string relativePath, DataSourceNode node, bool overwrite = true);

    /// <summary>Serialize a strongly-typed object to a file in the save via registered converters.</summary>
    void WriteObject<T>(string relativePath, T value, bool overwrite = true);

    /// <summary>Delete a file from the save's extra/ subdirectory.</summary>
    void DeleteFile(string relativePath);
}
