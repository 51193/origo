namespace Origo.Core.Snd;

/// <summary>
///     Context passed to <c>BeforeQuit</c> hooks during entity teardown. It is
///     read-only for save-scoped files and exposes no deferred scheduling,
///     persistence/lifecycle orchestration, or progress state-machine mutation.
///     Deferred actions are intentionally absent because host shutdown does not
///     drain future frames. The state-machine mutation ban is phase-wide:
///     runtime hooks invoked from this quit phase are also rejected.
/// </summary>
public interface IBeforeQuitContext : IStrategyReadContext
{
}
