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

    /// <summary>Clone a template and optionally override the name, for batch entity creation.</summary>
    SndMetaData CloneTemplate(string templateKey, string? overrideName = null);
}
