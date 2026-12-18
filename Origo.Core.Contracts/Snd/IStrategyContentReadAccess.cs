using Origo.Core.Abstractions.Snd;

namespace Origo.Core.Snd;

/// <summary>
///     Read-only content access for strategy hooks: static resource reads and
///     template cloning. Static resource writes and map reloads are host/tooling
///     work and are not exposed to strategies.
/// </summary>
public interface IStrategyContentReadAccess : ISndFileReadAccess, ISndTemplateReadAccess
{
}
