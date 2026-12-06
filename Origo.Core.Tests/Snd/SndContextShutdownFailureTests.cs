using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core;
using Origo.Core.Snd;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;
using Origo.TestSupport;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Regression tests for the workflow teardown invariant: when disposing
///     the previous ProgressRun throws (a reachable path through a throwing
///     quit hook), the context must still clear its ProgressRun reference.
///     A stale reference would expose a disposed progress run to the next
///     save/load request instead of failing with the "no active ProgressRun"
///     contract.
/// </summary>
public class SndContextShutdownFailureTests
{
    [Fact]
    public void Workflow_WhenOldProgressDisposeThrows_ClearsProgressRunReference()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var fs = new TestMemoryFileSystem();
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        runtime.SndWorld.RegisterStrategy(() => new NoopPushStrategy());
        runtime.SndWorld.RegisterStrategy(() => new ThrowOnQuitPopStrategy());

        var dataSourceIo = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(
            runtime, dataSourceIo, metaAccess, pathResolver,
            "root", "initial", "entry.json")
        {
            AutoDiscoverStrategies = false
        });

        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");

        ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var foreground = ctx.Runtime.SessionManager.ForegroundSession
            ?? throw new InvalidOperationException("Test setup failed: no foreground session after entry load.");
        var machine = foreground.GetSessionStateMachines().CreateOrGet("boom", NoopPushIndex, ThrowOnQuitPopIndex);
        machine.Push("armed");

        // A second entry workflow disposes the old ProgressRun. The session
        // state machine's quit-time pop hook throws, so Dispose propagates
        // after its cleanup steps complete.
        ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        var ex = Assert.ThrowsAny<Exception>(() => ctx.FlushFrame());
        Assert.Contains("POP_QUIT_BOOM", ex.Message, StringComparison.Ordinal);

        Assert.Null(ctx.Runtime.SessionManager.ForegroundSession);
        Assert.Null(ctx._progressRun);
    }




    [Fact]
    public void Shutdown_DuringSwitchTeardown_ThrowsBeforeTouchingProgress()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var fs = new TestMemoryFileSystem();
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        var dataSourceIo = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(
            runtime, dataSourceIo, metaAccess, pathResolver, "root", "initial", "entry.json")
        {
            AutoDiscoverStrategies = false
        });

        ctx.BeginSwitchTeardown();
        try
        {
            var ex = Assert.Throws<InvalidOperationException>(() => ctx.Shutdown());
            Assert.Contains("level switch", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            ctx.EndSwitchTeardown();
        }

        ctx.Shutdown();
    }

    [Fact]
    public void Shutdown_WhenCurrentDeleteFails_RetriesCleanupWithoutReplayingHooks()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var fs = new TestMemoryFileSystem();
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        var dataSourceIo = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(
            runtime, dataSourceIo, metaAccess, pathResolver, "root", "initial", "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");
        ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();
        fs.SeedFile("root/current/retry_probe.txt", "probe");

        fs.BeforeDeleteDirectory = path =>
        {
            if (path.EndsWith("current", StringComparison.Ordinal))
                throw new IOException("simulated current delete failure");
        };

        Assert.Throws<IOException>(() => ctx.Shutdown());
        Assert.Null(ctx.Blackboard.ProgressBlackboard);
        Assert.True(fs.DirectoryExists("root/current"));

        // The retry must only run idempotent cleanup: no progress run exists,
        // and the context becomes terminal after the cleanup succeeds.
        fs.BeforeDeleteDirectory = null;
        ctx.Shutdown();

        Assert.False(fs.DirectoryExists("root/current"));
        ctx.Shutdown();
        Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
    }





    [Fact]
    public void Switch_WhenDeferredActionThrows_ReleasesWorkflowGuardForLaterWorkflows()
    {
        var fs = new TestMemoryFileSystem();
        var ctx = CreateEntryContext(fs);
        ((ISndContext)ctx).Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        // Seed a target level with an unreadable scene so the deferred switch
        // action fails while loading the new foreground.
        fs.SeedFile("root/current/level_broken/snd_scene.json", "{invalid}");
        fs.SeedFile("root/current/level_broken/session.json", "{}");
        fs.SeedFile("root/current/level_broken/session_state_machines.json", """{"machines":[]}""");

        // A valid recovery target for the workflow after the failed switch.
        fs.SeedFile("root/current/level_recovered/snd_scene.json", "[]");
        fs.SeedFile("root/current/level_recovered/session.json", "{}");
        fs.SeedFile("root/current/level_recovered/session_state_machines.json", """{"machines":[]}""");

        // The level id "broken" maps to current/level_broken/snd_scene.json.
        ((ISndContext)ctx).Persistence.Save.RequestSwitchForegroundLevel("broken");
        var failure = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
        Assert.DoesNotContain("already in progress", failure.Message, StringComparison.Ordinal);

        // The failed switch released the lifecycle-workflow guard: a subsequent
        // switch, save, and shutdown all run without an "already in progress"
        // error (the run itself stays alive).
        ((ISndContext)ctx).Persistence.Save.RequestSwitchForegroundLevel("recovered");
        Assert.Null(Record.Exception(() => ctx.FlushFrame()));
        var foreground = ctx.Runtime.SessionManager.ForegroundSession;
        Assert.NotNull(foreground);
        Assert.Equal("recovered", foreground!.LevelId);

        ((ISndContext)ctx).Persistence.Save.RequestSaveGame("after_failed_switch");
        Assert.Null(Record.Exception(() => ctx.FlushFrame()));
        Assert.Contains("after_failed_switch", ((ISndContext)ctx).Persistence.Save.ListSaves());

        ctx.Shutdown();
        Assert.Null(ctx.Blackboard.ProgressBlackboard);
    }

    private static SndContext CreateEntryContext(TestMemoryFileSystem fs)
    {
        var logger = new TestLogger();
        // Full-memory adapter host so foreground entities are real SndEntity
        // instances whose AfterSpawn/BeforeSave hooks actually run. The bare
        // TestSndSceneHost creates lifecycle-less dummy entities.
        var host = new FullMemorySndSceneHost(logger);
        var runtime = TestFactory.CreateRuntime(
            logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), fs);
        host.BindWorld(runtime.SndWorld);
        var dataSourceIo = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(
            runtime, dataSourceIo, metaAccess, pathResolver, "root", "initial", "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        host.BindContext(ctx);
        fs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        fs.SeedFile("res://levels/main_menu.json", "[]");
        return ctx;
    }

    private const string NoopPushIndex = "shutdown.noop_push";
    private const string ThrowOnQuitPopIndex = "shutdown.throw_quit_pop";






    /// <summary>
    ///     AfterLoad hook that requests shutdown and records the rejection, so a
    ///     level switch can complete while proving the workflow guard fired.
    /// </summary>

    [StrategyIndex(NoopPushIndex)]
    private sealed class NoopPushStrategy : StateMachineStrategyBase
    {
    }


    [StrategyIndex(ThrowOnQuitPopIndex)]
    private sealed class ThrowOnQuitPopStrategy : StateMachineStrategyBase
    {
        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            throw new InvalidOperationException("POP_QUIT_BOOM");
    }
}
