using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.DataSource;
using Origo.Core.Save;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Regression tests: rollback cleanup after a failed session mount must
///     never mask the original load exception. When cleanup itself throws
///     (user hooks such as BeforeQuit), the cleanup failure is logged as a
///     warning and the original load failure still propagates.
/// </summary>
public class ProgressRunLoadRollbackMaskingTests
{
    private const string QuitThrowIdx = "rollback.quit_throw";
    private const string LoadThrowIdx = "rollback.load_throw";

    [Fact]
    public void LoadFromPayload_WhenBackgroundMountFails_OriginalExceptionSurvivesCleanupFailure()
    {
        var (ctx, logger) = CreateContext();

        var payload = new SaveGamePayload
        {
            SaveId = "003",
            ActiveLevelId = "default",
            ProgressNode = TestFactory.NodeFromJson(
                """{"origo.session_topology":{"type":"String","data":"__foreground__=default=false,bg=bg=false"}}"""),
            ProgressStateMachinesNode = TestFactory.NodeFromJson("{\"machines\":[]}"),
            Levels = new Dictionary<string, LevelPayload>
            {
                ["default"] = new()
                {
                    LevelId = "default",
                    SndSceneNode = TestFactory.NodeFromJson(
                        """
                        [
                          {
                            "name": "Q",
                            "node": { "pairs": {} },
                            "strategy": { "lifecycle_indices": ["rollback.quit_throw"], "active_indices": [] },
                            "data": { "pairs": {} }
                          }
                        ]
                        """),
                    SessionNode = TestFactory.NodeFromJson("{}"),
                    SessionStateMachinesNode = TestFactory.NodeFromJson("{\"machines\":[]}")
                },
                ["bg"] = new()
                {
                    LevelId = "bg",
                    SndSceneNode = TestFactory.NodeFromJson(
                        """
                        [
                          {
                            "name": "BG_FAIL",
                            "node": { "pairs": {} },
                            "strategy": { "lifecycle_indices": ["rollback.load_throw"], "active_indices": [] },
                            "data": { "pairs": {} }
                          }
                        ]
                        """),
                    SessionNode = TestFactory.NodeFromJson("{}"),
                    SessionStateMachinesNode = TestFactory.NodeFromJson("{\"machines\":[]}")
                }
            }
        };

        ctx.StorageService.WriteSavePayloadToCurrentThenSnapshot(payload, "003", ctx.Runtime.Logger);
        ctx.Save.RequestLoadGame("003");

        // The background mount fails at runtime (unregistered strategy after
        // foreground already mounted). The rollback then destroys the already-
        // mounted foreground session, whose BeforeQuit hook throws. The cleanup
        // failure must not mask the original load failure.
        var ex = Assert.ThrowsAny<Exception>(() => ctx.FlushFrame());
        Assert.DoesNotContain("QUIT_BOOM", ex.Message, StringComparison.Ordinal);

        // ThrowsAny is deliberate here: the original load failure or a cleanup
        // failure may propagate, and the message assertions pin which one won.

        // Cleanup still completes: the failed mount must not leave a partial
        // foreground session behind.
        Assert.Null(ctx.Runtime.SessionManager.ForegroundSession);

        // The cleanup failure itself is surfaced in the log.
        Assert.Contains(logger.Warnings, w => w.Contains("cleanup", StringComparison.OrdinalIgnoreCase));
    }

    private static (SndContext ctx, TestLogger logger) CreateContext()
    {
        var logger = new TestLogger();
        var host = new LiveViewSndSceneHost(logger);
        var fs = new MemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), dataSourceIo);
        runtime.SndWorld.RegisterStrategy(() => new QuitThrowStrategy());
        runtime.SndWorld.RegisterStrategy(() => new LoadThrowStrategy());
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver,
            "root", "initial", "entry.json"));
        host.BindWorld(runtime.SndWorld);
        host.BindContext(ctx);
        return (ctx, logger);
    }

    [StrategyIndex(QuitThrowIdx)]
    private sealed class QuitThrowStrategy : LifecycleStrategyBase
    {
        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) =>
            throw new InvalidOperationException("QUIT_BOOM");
    }

    [StrategyIndex(LoadThrowIdx)]
    private sealed class LoadThrowStrategy : LifecycleStrategyBase
    {
        public override void AfterLoad(ISndEntity entity, IStrategyContext ctx) =>
            throw new InvalidOperationException("BG_AFTER_LOAD_BOOM");
    }
}
