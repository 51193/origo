using System;
using Origo.Core.Abstractions.Logging;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Save;
using Origo.Core.Save.Storage;

namespace Origo.Core.Snd;

/// <summary>
///     Internal workflow collaborator for <see cref="SndContext" /> owning
///     save-load, initial-save, and main-menu entry workflows, plus safe
///     mount/rollback of a freshly constructed <see cref="ProgressRun" />.
/// </summary>
internal sealed class SndContextWorkflows(SndContext owner)
{
    internal ProgressRun LoadOrContinueStrict(string saveId)
    {
        return owner.RunWorkflow(() =>
        {
            using var progressNode = owner.StorageService.ReadProgressNodeFromSnapshot(saveId)
                ?? throw new InvalidOperationException($"Missing required progress.json in save '{saveId}'.");
            var progressDict = owner.Runtime.SndWorld.ReadTypedDataMap(progressNode);

            if (!progressDict.TryGetValue(WellKnownKeys.SessionTopology, out var topologyData)
                || !topologyData.TryGetString(out var rawTopology)
                || string.IsNullOrWhiteSpace(rawTopology))
                throw new InvalidOperationException(
                    $"Cannot determine foreground level from '{WellKnownKeys.SessionTopology}' in progress for save '{saveId}'.");

            var activeLevelId = SessionTopologyCodec.ExtractForegroundLevelId(rawTopology);

            var payload = owner.StorageService.ReadSavePayloadFromSnapshot(saveId, activeLevelId);
            try
            {
                owner.StorageService.DeleteCurrentDirectory();
                owner.StorageService.WriteSavePayloadToCurrent(payload);
                owner.StorageService.RestoreExtraFilesFromSnapshot(saveId);

                var progressRun = owner.CreateProgressRun(saveId);
                owner.SetProgressRun(progressRun);
                MountNewProgressRun(progressRun, () => progressRun.LoadFromPayload(payload));
                owner._systemRun.SetActiveSaveSlot(saveId);
                return progressRun;
            }
            finally
            {
                SavePayloadDisposal.Dispose(payload);
            }
        });
    }

    internal void ExecuteLoadInitialSaveNow()
    {
        owner.RunWorkflow(() =>
        {
            var payload = owner.InitialStorageService.ReadSavePayloadFromSnapshot(
                SndDefaults.InitialSaveId,
                owner.InitialLevelId);
            try
            {
                payload.SaveId = SndDefaults.InitialSaveId;

                owner.StorageService.DeleteCurrentDirectory();
                owner.StorageService.WriteSavePayloadToCurrent(payload);
                owner.StorageService.RestoreExtraFilesFromSnapshot(
                    owner.InitialStorageService, SndDefaults.InitialSaveId);

                var progressRun = owner.CreateProgressRun(SndDefaults.InitialSaveId, isSyntheticSave: true);
                owner.SetProgressRun(progressRun);
                MountNewProgressRun(progressRun, () => progressRun.LoadFromPayload(payload));
                owner._systemRun.SystemBlackboard.SetValue(WellKnownKeys.ActiveSaveId, string.Empty);
            }
            finally
            {
                SavePayloadDisposal.Dispose(payload);
            }
        });
    }

    internal void ExecuteLoadMainMenuEntrySaveNow()
    {
        owner.RunWorkflow(() =>
        {
            owner.StorageService.DeleteCurrentDirectory();

            var progressRun = owner.CreateProgressRun(SndDefaults.InitialSaveId, isSyntheticSave: true);
            owner.SetProgressRun(progressRun);
            MountNewProgressRun(progressRun, () =>
            {
                var sndScenePath = ResolveMainMenuSndScenePath(out var mainMenuLevelId);
                progressRun.LoadAndMountForeground(mainMenuLevelId);
                OrigoAutoInitializer.LoadAndSpawnFromFile(
                    sndScenePath,
                    owner.Runtime.SndWorld,
                    progressRun.SessionManager.ForegroundSession!,
                    owner.DataSourceIo,
                    owner.Runtime.Logger);
            });

            owner.MarkBootstrapCompletedIfStarted();
        });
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
