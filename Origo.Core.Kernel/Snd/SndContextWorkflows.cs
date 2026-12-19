using System;
using System.Collections.Generic;
using System.Diagnostics;
using Origo.Core.Abstractions.Logging;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Save;
using Origo.Core.Save.Storage;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;

namespace Origo.Core.Snd;

/// <summary>
///     Internal workflow collaborator for <see cref="SndContext" /> owning
///     save-load, initial-save, and main-menu entry workflows, plus safe
///     mount/rollback of a freshly constructed <see cref="ProgressRun" />.
/// </summary>
internal sealed class SndContextWorkflows(SndContext owner)
{
    internal void LoadOrContinueStrict(string saveId)
    {
        owner.RunWorkflow(
            prepare: () => PrepareSnapshotPayload(saveId),
            mount: payload =>
            {
                WritePayloadAndRestoreExtra(payload, owner.StorageService, saveId);

                var progressRun = owner.CreateProgressRun(saveId);
                owner.SetProgressRun(progressRun);
                MountNewProgressRun(progressRun, () => progressRun.LoadFromPayload(payload, announce: false));
                RunPostMountStepOrAnnounce(progressRun, () => owner._systemRun.SetActiveSaveSlot(saveId));
            },
            cleanupPrepared: SavePayloadDisposal.Dispose);
    }

    internal void ExecuteLoadInitialSaveNow()
    {
        owner.RunWorkflow(
            prepare: () =>
            {
                var payload = owner.InitialStorageService.ReadSavePayloadFromSnapshot(
                    SndDefaults.InitialSaveId,
                    owner.InitialLevelId);
                try
                {
                    payload.SaveId = SndDefaults.InitialSaveId;
                    ValidatePayloadBeforeTeardown(payload);
                    return payload;
                }
                catch
                {
                    SavePayloadDisposal.Dispose(payload);
                    throw;
                }
            },
            mount: payload =>
            {
                WritePayloadAndRestoreExtra(payload, owner.InitialStorageService, SndDefaults.InitialSaveId);

                var progressRun = owner.CreateProgressRun(SndDefaults.InitialSaveId, isSyntheticSave: true);
                owner.SetProgressRun(progressRun);
                MountNewProgressRun(progressRun, () => progressRun.LoadFromPayload(payload, announce: false));
                RunPostMountStepOrAnnounce(
                    progressRun,
                    () => owner._systemRun.SystemBlackboard.SetValue(WellKnownKeys.ActiveSaveId, string.Empty));
            },
            cleanupPrepared: SavePayloadDisposal.Dispose);
    }

    internal void ExecuteLoadMainMenuEntrySaveNow()
    {
        owner.RunWorkflow(
            prepare: () =>
            {
                var sndScenePath = ResolveMainMenuSndScenePath(out var mainMenuLevelId);
                SavePathLayout.ValidateLevelId(mainMenuLevelId, nameof(mainMenuLevelId));
                var metaList = OrigoAutoInitializer.LoadMetaListFromConfigFile(
                    sndScenePath,
                    owner.Runtime.SndWorld,
                    owner.DataSourceIo,
                    owner.Runtime.Logger);
                ValidateEntityMetaList(metaList, mainMenuLevelId);
                return (MainMenuLevelId: mainMenuLevelId, SndScenePath: sndScenePath, MetaList: metaList);
            },
            mount: prepared =>
            {
                owner.StorageService.DeleteCurrentDirectory();

                var progressRun = owner.CreateProgressRun(SndDefaults.InitialSaveId, isSyntheticSave: true);
                owner.SetProgressRun(progressRun);
                MountNewProgressRun(progressRun, () =>
                {
                    var watch = Stopwatch.StartNew();
                    progressRun.LoadAndMountForeground(prepared.MainMenuLevelId, announce: false);
                    OrigoAutoInitializer.SpawnResolvedMetaList(
                        prepared.MetaList,
                        progressRun.SessionManager.ForegroundSession!,
                        prepared.SndScenePath,
                        owner.Runtime.Logger,
                        watch);
                });

                owner.MarkBootstrapCompletedIfStarted();
            });
    }

    private void RunPostMountStepOrAnnounce(ProgressRun progressRun, Action postMountStep)
    {
        try
        {
            postMountStep();
        }
        catch
        {
            // The new ProgressRun and foreground session are already live and
            // are not rolled back by a post-mount system.json write failure;
            // announce the live foreground so listeners do not stay stranded at null.
            try
            {
                progressRun.NotifyForegroundReady();
            }
            catch (Exception notifyEx)
            {
                owner.Runtime.Logger.Log(LogLevel.Warning, nameof(SndContext),
                    new LogMessageBuilder()
                        .AddContext("saveId", progressRun.SaveId)
                        .Build($"ForegroundSessionChanged notification after post-mount failure failed: {notifyEx.Message}"));
            }

            throw;
        }
    }

    private SaveGamePayload PrepareSnapshotPayload(string saveId)
    {
        SaveGamePayload payload;
        if (owner.StorageService is DefaultSaveStorageService defaultStorage)
        {
            // Validates meta.map format version BEFORE decoding progress.json
            // and reads progress.json only once.
            payload = defaultStorage.ReadSavePayloadFromSnapshot(
                saveId,
                progressNode => ExtractForegroundLevelId(progressNode, saveId));
        }
        else
        {
            using var progressNode = owner.StorageService.ReadProgressNodeFromSnapshot(saveId)
                ?? throw new InvalidOperationException($"Missing required progress.json in save '{saveId}'.");
            var activeLevelId = ExtractForegroundLevelId(progressNode, saveId);
            payload = owner.StorageService.ReadSavePayloadFromSnapshot(saveId, activeLevelId);
        }

        try
        {
            ValidatePayloadBeforeTeardown(payload);
            return payload;
        }
        catch
        {
            SavePayloadDisposal.Dispose(payload);
            throw;
        }
    }

    private string ExtractForegroundLevelId(DataSourceNode progressNode, string saveId)
    {
        var progressDict = owner.Runtime.SndWorld.ReadTypedDataMap(progressNode);
        if (!progressDict.TryGetValue(WellKnownKeys.SessionTopology, out var topologyData)
            || !topologyData.TryGetString(out var rawTopology)
            || string.IsNullOrWhiteSpace(rawTopology))
            throw new InvalidOperationException(
                $"Cannot determine foreground level from '{WellKnownKeys.SessionTopology}' in progress for save '{saveId}'.");

        return SessionTopologyCodec.ExtractForegroundLevelId(rawTopology);
    }

    /// <summary>
    ///     Performs side-effect-free validation of a save payload (progress
    ///     blackboard, session topology, level-set 1:1 matching, state-machine
    ///     structures, and per-level scene/session decoding) BEFORE the active
    ///     <see cref="ProgressRun" /> is torn down and <c>current/</c> is deleted.
    /// </summary>
    private void ValidatePayloadBeforeTeardown(SaveGamePayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        SavePayloadWriter.ValidatePayload(payload);

        var progressDict = owner.Runtime.SndWorld.ReadTypedDataMap(payload.ProgressNode);
        var stagedProgress = new Blackboard.Blackboard();
        stagedProgress.DeserializeAll(progressDict);

        var (foundTopology, rawTopology) = stagedProgress.TryGet<string>(WellKnownKeys.SessionTopology);
        if (!foundTopology || string.IsNullOrWhiteSpace(rawTopology))
            throw new InvalidOperationException(
                $"Progress blackboard missing required '{WellKnownKeys.SessionTopology}' before load.");

        var topology = SessionTopologyCodec.Parse(rawTopology);
        if (topology.Count == 0)
            throw new InvalidOperationException(
                $"Progress blackboard missing required '{WellKnownKeys.SessionTopology}' before load.");

        ProgressRun.ValidatePayloadTopology(topology, payload);

        var progressMachines = owner.Runtime.SndWorld.ConverterRegistry.Read<StateMachineContainerPayload>(
            payload.ProgressStateMachinesNode);
        ValidateStateMachineContainerPayload(progressMachines, "progress");

        foreach (var (levelId, levelPayload) in payload.Levels)
        {
            ArgumentNullException.ThrowIfNull(levelPayload);
            if (levelPayload.SessionNode is null || levelPayload.SessionNode.IsNull)
                throw new InvalidOperationException(
                    $"Level payload for '{levelId}' has a null session node: " +
                    "the save data is corrupted or was written by an incompatible version.");
            if (levelPayload.SessionStateMachinesNode is null || levelPayload.SessionStateMachinesNode.IsNull)
                throw new InvalidOperationException(
                    $"Level payload for '{levelId}' has a null session state machines node: " +
                    "the save data is corrupted or was written by an incompatible version.");
            if (levelPayload.SndSceneNode is null || levelPayload.SndSceneNode.IsNull)
                throw new InvalidOperationException(
                    $"Level payload for '{levelId}' has a null scene node: " +
                    "the save data is corrupted or was written by an incompatible version.");

            var sessionDict = owner.Runtime.SndWorld.ReadTypedDataMap(levelPayload.SessionNode);
            var stagedSession = new Blackboard.Blackboard();
            stagedSession.DeserializeAll(sessionDict);

            var sessionMachines = owner.Runtime.SndWorld.ConverterRegistry.Read<StateMachineContainerPayload>(
                levelPayload.SessionStateMachinesNode);
            ValidateStateMachineContainerPayload(sessionMachines, $"session '{levelId}'");

            if (levelPayload.SndSceneNode.Kind != DataSourceNodeKind.Array)
                throw new InvalidOperationException("SND scene serialization data must be in array format.");

            var metaList = owner.Runtime.SndWorld.ResolveMetaListFromJsonArray(levelPayload.SndSceneNode);
            ValidateEntityMetaList(metaList, levelId);
        }
    }

    private void ValidateStateMachineContainerPayload(StateMachineContainerPayload? payload, string scope)
    {
        if (payload?.Machines is null)
            throw new InvalidOperationException($"StateMachineContainerPayload for {scope} is null or missing machines.");

        var pool = owner.Runtime.SndWorld.StrategyPool;
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in payload.Machines)
        {
            if (entry is null)
                throw new InvalidOperationException($"StateMachineEntry in {scope} cannot be null.");
            if (string.IsNullOrWhiteSpace(entry.Key))
                throw new InvalidOperationException($"StateMachineEntry key is required in {scope}.");
            if (!seenKeys.Add(entry.Key))
                throw new InvalidOperationException($"Duplicate state machine key '{entry.Key}' in {scope} payload.");
            if (string.IsNullOrWhiteSpace(entry.PushIndex))
                throw new InvalidOperationException($"StateMachineEntry '{entry.Key}' in {scope} is missing push index.");
            if (string.IsNullOrWhiteSpace(entry.PopIndex))
                throw new InvalidOperationException($"StateMachineEntry '{entry.Key}' in {scope} is missing pop index.");
            pool.ValidateRegisteredType<StateMachineStrategyBase>(entry.PushIndex);
            pool.ValidateRegisteredType<StateMachineStrategyBase>(entry.PopIndex);

            if (entry.Stack is null)
                throw new InvalidOperationException($"StateMachineEntry '{entry.Key}' in {scope} stack is required.");
            foreach (var state in entry.Stack)
            {
                if (string.IsNullOrWhiteSpace(state))
                    throw new InvalidOperationException(
                        $"StateMachineEntry '{entry.Key}' in {scope} contains a null or whitespace state name.");
            }
        }
    }

    private void ValidateEntityMetaList(IReadOnlyList<Metadata.SndMetaData> metaList, string levelId)
    {
        var pool = owner.Runtime.SndWorld.StrategyPool;
        var mappings = owner.Runtime.SndWorld.Mappings;
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var meta in metaList)
        {
            ArgumentNullException.ThrowIfNull(meta);
            if (string.IsNullOrWhiteSpace(meta.Name))
                throw new ArgumentException("Entity name cannot be null or whitespace.");
            if (!seenNames.Add(meta.Name))
                throw new InvalidOperationException(
                    $"Duplicate entity name '{meta.Name}' in level '{levelId}' save payload.");
            if (meta.NodeMetaData is null)
                throw new InvalidOperationException(
                    $"Entity '{meta.Name}' in level '{levelId}' is missing required NodeMetaData.");
            if (meta.StrategyMetaData is null)
                throw new InvalidOperationException(
                    $"Entity '{meta.Name}' in level '{levelId}' is missing required StrategyMetaData.");
            if (meta.DataMetaData is null)
                throw new InvalidOperationException(
                    $"Entity '{meta.Name}' in level '{levelId}' is missing required DataMetaData.");

            foreach (var (nodeKey, resourceId) in meta.NodeMetaData.Pairs)
            {
                if (string.IsNullOrWhiteSpace(nodeKey))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' contains a null or whitespace node key.");
                if (string.IsNullOrWhiteSpace(resourceId))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' node '{nodeKey}' in level '{levelId}' has an empty resource id.");
                _ = mappings.ResolveSceneAlias(resourceId);
            }

            var seenLifecycle = new HashSet<string>(StringComparer.Ordinal);
            foreach (var index in meta.StrategyMetaData.LifecycleIndices)
            {
                if (string.IsNullOrWhiteSpace(index))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' contains a null or whitespace lifecycle strategy index.");
                if (!seenLifecycle.Add(index))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' declares duplicate lifecycle strategy '{index}'.");
                pool.ValidateRegisteredType<LifecycleStrategyBase>(index);
            }

            var seenActive = new HashSet<string>(StringComparer.Ordinal);
            foreach (var index in meta.StrategyMetaData.ActiveIndices)
            {
                if (string.IsNullOrWhiteSpace(index))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' contains a null or whitespace active strategy index.");
                if (!seenActive.Add(index))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' declares duplicate active strategy '{index}'.");
                pool.ValidateRegisteredType<ActiveStrategyBase>(index);
            }

            foreach (var (key, value) in meta.DataMetaData.Pairs)
            {
                if (string.IsNullOrWhiteSpace(key))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' contains a null or whitespace data key.");
                if (value.IsNull || (value._ref is null && !value.DataType.IsValueType))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' data entry '{key}' in level '{levelId}' contains a null value; " +
                        "entity data values must be non-null.");
            }
        }

        // Validate observer bindings in a second pass after every entity name in
        // the level has been collected so forward references resolve accurately.
        foreach (var meta in metaList)
        {
            var seenObserverBindings = new HashSet<(string Target, string ObserverIndex)>();
            foreach (var binding in meta.StrategyMetaData!.ObserverIndices)
            {
                if (binding is null)
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' contains a null observer binding.");
                if (string.IsNullOrWhiteSpace(binding.Target))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' contains an observer binding with an empty target.");
                if (!seenNames.Contains(binding.Target))
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' declares an observer targeting '{binding.Target}', " +
                        "but no entity with that name exists in the level.");
                if (binding.ObserverIndices is null || binding.ObserverIndices.Count == 0)
                    throw new InvalidOperationException(
                        $"Entity '{meta.Name}' in level '{levelId}' observer binding for '{binding.Target}' " +
                        "must contain at least one observer strategy index.");

                foreach (var observerIndex in binding.ObserverIndices)
                {
                    if (string.IsNullOrWhiteSpace(observerIndex))
                        throw new InvalidOperationException(
                            $"Entity '{meta.Name}' in level '{levelId}' observer binding for '{binding.Target}' " +
                            "contains a null or whitespace observer strategy index.");
                    if (!seenObserverBindings.Add((binding.Target, observerIndex)))
                        throw new InvalidOperationException(
                            $"Entity '{meta.Name}' in level '{levelId}' declares duplicate observer '{observerIndex}' " +
                            $"targeting '{binding.Target}'.");
                    pool.ValidateRegisteredType<ObserverStrategyBase>(observerIndex);
                }
            }
        }
    }

    private void WritePayloadAndRestoreExtra(
        SaveGamePayload payload,
        ISaveStorageService sourceStorage,
        string sourceSaveId)
    {
        owner.StorageService.DeleteCurrentDirectory();
        try
        {
            if (owner.StorageService is DefaultSaveStorageService defaultStorage)
            {
                // Keep .write_in_progress active across both the payload write and
                // extra/ restoration so a mid-restore failure leaves current/
                // visibly marked as interrupted even on hard crash.
                defaultStorage.WriteSavePayloadAndRestoreExtraToCurrent(payload, sourceStorage, sourceSaveId);
                return;
            }

            owner.StorageService.WriteSavePayloadToCurrent(payload);
            if (ReferenceEquals(sourceStorage, owner.StorageService))
                owner.StorageService.RestoreExtraFilesFromSnapshot(sourceSaveId);
            else
                owner.StorageService.RestoreExtraFilesFromSnapshot(sourceStorage, sourceSaveId);
        }
        catch
        {
            TryCleanupDirtyCurrentDirectory(sourceSaveId);
            throw;
        }
    }

    private void TryCleanupDirtyCurrentDirectory(string saveId)
    {
        try
        {
            owner.StorageService.DeleteCurrentDirectory();
        }
        catch (Exception cleanupEx)
        {
            owner.Runtime.Logger.Log(LogLevel.Warning, nameof(SndContext),
                new LogMessageBuilder()
                    .AddContext("saveId", saveId)
                    .Build($"Cleanup of partially staged current/ directory failed: {cleanupEx.Message}"));
        }
    }

    private void MountNewProgressRun(ProgressRun progressRun, Action mount)
    {
        ArgumentNullException.ThrowIfNull(progressRun);
        ArgumentNullException.ThrowIfNull(mount);

        try
        {
            mount();
        }
        catch
        {
            try
            {
                progressRun.Dispose();
            }
            catch (Exception disposeEx)
            {
                owner.Runtime.Logger.Log(LogLevel.Warning, nameof(SndContext),
                    new LogMessageBuilder()
                        .AddContext("saveId", progressRun.SaveId)
                        .Build($"Progress run cleanup after failed mount failed: {disposeEx.Message}"));
            }
            finally
            {
                owner.SetProgressRun(null);
            }

            throw;
        }
    }

    private string ResolveMainMenuSndScenePath(out string mainMenuLevelId)
    {
        using var entry = owner.DataSourceIo.ReadTree(owner.EntryConfigPath);
        if (entry.Kind != DataSourceNodeKind.Map)
            throw new InvalidOperationException(
                $"Entry config '{owner.EntryConfigPath}' must be a levels map " +
                $"({{ \"levels\": {{ \"<id>\": {{ \"snd_scene\": \"...\" }} }}, \"main_menu_level\": \"<id>\" }}), " +
                $"but found {entry.Kind}.");

        if (!entry.ContainsKey("main_menu_level"))
            throw new InvalidOperationException(
                $"Entry config '{owner.EntryConfigPath}' is missing the 'main_menu_level' key.");

        mainMenuLevelId = entry["main_menu_level"].AsString();
        if (string.IsNullOrWhiteSpace(mainMenuLevelId))
            throw new InvalidOperationException(
                $"Entry config '{owner.EntryConfigPath}' has an empty 'main_menu_level'.");

        if (!entry.ContainsKey("levels") || !entry["levels"].ContainsKey(mainMenuLevelId))
            throw new InvalidOperationException(
                $"Entry config '{owner.EntryConfigPath}' does not define level '{mainMenuLevelId}' under 'levels'.");

        var sndScenePath = entry["levels"][mainMenuLevelId]["snd_scene"].AsString();
        if (string.IsNullOrWhiteSpace(sndScenePath))
            throw new InvalidOperationException(
                $"Entry config '{owner.EntryConfigPath}' level '{mainMenuLevelId}' has an empty 'snd_scene' path.");

        return sndScenePath;
    }
}
