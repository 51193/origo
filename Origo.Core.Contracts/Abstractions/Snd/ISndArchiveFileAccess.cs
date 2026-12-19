using Origo.Core.DataSource;

namespace Origo.Core.Abstractions.Snd;

/// <summary>
///     Read-only access to the active save's <c>extra/</c> files.
/// </summary>
public interface ISndArchiveReadAccess
{
    /// <summary>Read a file from the save's <c>extra/</c> subdirectory and parse it as a <see cref="DataSourceNode" /> tree.</summary>
    DataSourceNode ReadFile(string relativePath);

    /// <summary>Check whether a file exists in the save's <c>extra/</c> subdirectory.</summary>
    bool FileExists(string relativePath);

    /// <summary>Read a file from the save and deserialize it as a strongly-typed object.</summary>
    T ReadObject<T>(string relativePath);
}

/// <summary>
///     Read/write access to the active save's <c>extra/</c> files, shared by the
///     host facade (<see cref="Origo.Core.Snd.ISndContextPersistence.ArchiveFileAccess" />)
///     and the save-scoped <see cref="Origo.Core.Snd.IBeforeSaveContext.ArchiveFiles" /> view.
/// </summary>
public interface ISndArchiveFileAccess : ISndArchiveReadAccess
{
    /// <summary>Serialize a <see cref="DataSourceNode" /> tree to a file in the save's <c>extra/</c> subdirectory.</summary>
    void WriteFile(string relativePath, DataSourceNode node, bool overwrite = true);

    /// <summary>Serialize a strongly-typed object to a file in the save via registered converters.</summary>
    void WriteObject<T>(string relativePath, T value, bool overwrite = true);

    /// <summary>Delete a file from the save's <c>extra/</c> subdirectory.</summary>
    void DeleteFile(string relativePath);
}
