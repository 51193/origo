using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Content capabilities of <see cref="ISndContext" />: template cloning,
///     static resource file access, and the entry configuration path.
/// </summary>
public interface ISndContextContent
{
    /// <summary>Template loading, cloning, and meta-list resolution.</summary>
    ISndTemplateAccess Template { get; }

    /// <summary>Static resource file access (paths relative to the project config directory).</summary>
    ISndFileAccess FileAccess { get; }

    /// <summary>Entry configuration path.</summary>
    string EntryConfigPath { get; }
}
