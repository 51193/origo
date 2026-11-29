using System;
using System.Runtime.CompilerServices;
using Origo.Core.Snd;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>Per-SND-context gameplay services. Replaces the process-global gameplay runtime for demo code.</summary>
public sealed class EvolutionGameSession
{
    private static readonly ConditionalWeakTable<ISndContext, EvolutionGameSession> Sessions = [];

    public EvolutionGameSession(ISndContext context, GameplayRuntime runtime, IProfileStorage profileStorage)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(profileStorage);
        Context = context;
        Runtime = runtime;
        ProfileStorage = profileStorage;
    }

    public ISndContext Context { get; }
    public GameplayRuntime Runtime { get; }

    /// <summary>Account-profile storage shared by frame-time progression writes.</summary>
    public IProfileStorage ProfileStorage { get; }
    internal SimulationProfiler Profiler { get; } = SimulationProfiler.CreateFromEnvironment();

    /// <summary>
    ///     Registers after the SND context is constructed. Frame-time strategies
    ///     resolve the session lazily; bootstrap-time hooks must not require it.
    /// </summary>
    public static void Register(EvolutionGameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Sessions.AddOrUpdate(session.Context, session);
    }

    public static EvolutionGameSession For(ISndContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Sessions.TryGetValue(context, out var session)
            ? session
            : throw new InvalidOperationException("No evolution gameplay session is registered for this SND context.");
    }
}
