using System.Threading;
using Origo.Core.Snd;

namespace Origo.Core.Tests;

/// <summary>
///     Test-only holder that lets a hook exercise host-level Shutdown even
///     though the production hook context intentionally does not expose it.
///     The value is AsyncLocal so parallel tests do not share a context.
/// </summary>
internal static class ShutdownTestContext
{
    private static readonly AsyncLocal<ISndContext?> _current = new();

    public static ISndContext? Current => _current.Value;

    public static void Set(ISndContext? context) => _current.Value = context;
}
