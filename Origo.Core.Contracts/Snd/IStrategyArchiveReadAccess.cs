using Origo.Core.DataSource;

namespace Origo.Core.Snd;

/// <summary>
///     Read-only access to the active save's <c>extra/</c> files. Writes go
///     through the save workflow's <see cref="IStrategyArchiveWriteAccess" />
///     during the BeforeSave hook window so a snapshot is written as one
///     consistent unit.
/// </summary>
public interface IStrategyArchiveReadAccess
{
    /// <summary>Read a file from the save's extra/ subdirectory and parse it as a DataSourceNode tree.</summary>
    DataSourceNode ReadFile(string relativePath);

    /// <summary>Check whether a file exists in the save's extra/ subdirectory.</summary>
    bool FileExists(string relativePath);

    /// <summary>Read a file from the save and deserialize it as a strongly-typed object.</summary>
    T ReadObject<T>(string relativePath);
}
