using System;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>Stores box identity/profile on the session blackboard and controller.</summary>
public static class BoxProfileCodec
{
    /// <summary>Persists the box profile on its session and controller.</summary>
    /// <param name="session">Mounted box session.</param>
    /// <param name="box">Box to persist.</param>
    public static void Save(ISessionRun session, EcologyBox box)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(box);
        var snapshot = new BoxProfileSnapshot
        {
            BoxId = box.Id,
            ProfileId = box.Profile.Id,
            UnlockIds = [.. box.Profile.UnlockIds],
            Seed = box.Seed,
            RootBase = box.RootBase
        };
        session.SessionBlackboard.SetValue(DemoKeys.BoxProfileSnapshotKey, snapshot);
        if (box.Controller is { } controller)
        {
            // Retain box.id and box.profile scalars for offline analysis tools
            // (Origo.EvolutionDemo.Analysis/IO/SaveSnapshotReader.cs).
            controller.SetData(DemoKeys.BoxId, box.Id);
            controller.SetData(DemoKeys.BoxProfile, box.Profile.Id);
            controller.SetData(DemoKeys.BoxProfileSnapshotKey, snapshot);
        }
    }

    /// <summary>Reads a box profile, preferring the session blackboard and falling back to the controller mirror.</summary>
    /// <param name="session">Mounted box session.</param>
    /// <param name="id">Stable box id when found.</param>
    /// <param name="profile">Box unlock profile when found.</param>
    /// <param name="seed">Simulation seed when found.</param>
    /// <param name="rootBase">Root namespace base when found.</param>
    /// <returns><see langword="true" /> when a valid profile was found.</returns>
    public static bool TryRead(
        ISessionRun session,
        out string id,
        out BoxUnlockProfile profile,
        out int seed,
        out int rootBase)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.SessionBlackboard.TryGet(DemoKeys.BoxProfileSnapshotKey, out var snapshot)
            && TryUnpack(snapshot, out id, out profile, out seed, out rootBase))
            return true;

        if (session.FindByName(DemoEntry.ControllerName) is { } controller
            && controller.TryGetData(DemoKeys.BoxProfileSnapshotKey, out var mirrored)
            && TryUnpack(mirrored, out id, out profile, out seed, out rootBase))
            return true;

        id = string.Empty;
        profile = null!;
        seed = 0;
        rootBase = 0;
        return false;
    }

    private static bool TryUnpack(
        BoxProfileSnapshot? snapshot,
        out string id,
        out BoxUnlockProfile profile,
        out int seed,
        out int rootBase)
    {
        if (snapshot is not null
            && !string.IsNullOrWhiteSpace(snapshot.BoxId)
            && !string.IsNullOrWhiteSpace(snapshot.ProfileId)
            && !snapshot.UnlockIds.IsDefaultOrEmpty)
        {
            id = snapshot.BoxId;
            profile = BoxUnlockProfile.Create(snapshot.ProfileId, snapshot.UnlockIds);
            seed = snapshot.Seed;
            rootBase = snapshot.RootBase;
            return true;
        }

        id = string.Empty;
        profile = null!;
        seed = 0;
        rootBase = 0;
        return false;
    }
}
