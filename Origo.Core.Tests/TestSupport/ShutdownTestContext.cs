using System;
using System.Threading;
using Origo.Core.Snd;

namespace Origo.Core.Tests;

/// <summary>
///     Test-only holder that lets a hook exercise host-level Shutdown even
///     though the production hook context intentionally does not expose it.
///     The value is AsyncLocal so parallel tests do not share a context; a
///     hook that fires without a bound value fails explicitly instead of
///     silently skipping the scenario.
/// </summary>
internal static class ShutdownTestContext
{
    private static readonly AsyncLocal<ISndContext?> _current = new();

    public static void Set(ISndContext? context) => _current.Value = context;

    public static ISndContext Require() =>
        _current.Value ?? throw new InvalidOperationException(
            "No full SND context is bound for this hook; call ShutdownTestContext.Set before running the hook.");
}
