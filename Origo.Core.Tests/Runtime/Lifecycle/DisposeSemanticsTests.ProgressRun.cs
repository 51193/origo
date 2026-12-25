using System;
using Origo.Core.DataSource;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Snd;
using Origo.Core.Snd.Scene;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Tests that verify the ProgressRun Dispose contract: directory cleanup,
///     idempotency, post-dispose state, and exception safety.
/// </summary>
public class DisposeSemanticsTestsProgressRun
{
    [Fact]
    public void ProgressRun_Dispose_DoesNotCallPersistProgress()
    {
        var (ctx, fs) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        ctx.StateFacet.ProgressBlackboard!.SetValue("test_key", 42);

        var progressRun = ctx.EnsureProgressRun();
        progressRun.Dispose();

        Assert.False(fs.FileExists("root/current/progress.json"));
    }

    [Fact]
    public void ProgressRun_Dispose_DeletesCurrentDirectory()
    {
        var (ctx, fs) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        var progressRun = ctx.EnsureProgressRun();
        ctx.Save.RequestSaveGame("temp");
        ctx.FlushFrame();

        Assert.True(fs.FileExists("root/current/progress.json"));

        progressRun.Dispose();

        Assert.False(fs.FileExists("root/current/progress.json"));
        Assert.False(fs.FileExists("root/current/progress_state_machines.json"));
    }

    [Fact]
    public void ProgressRun_Dispose_DeletesCurrentDirectory_EvenWhenEmpty()
    {
        var (ctx, fs) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        var progressRun = ctx.EnsureProgressRun();
        progressRun.Dispose();

        Assert.False(fs.FileExists("root/current/progress.json"));
    }

    [Fact]
    public void ProgressRun_Dispose_DeletesCurrentExtraFile()
    {
        var (ctx, fs) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();
        var progressRun = ctx.EnsureProgressRun();

        ctx.ArchiveFileAccess.WriteFile(
            "lifecycle-cleanup.json",
            DataSourceNode.CreateObject().Add("state", DataSourceNode.CreateString("persisted")));
        Assert.True(fs.FileExists("root/current/extra/lifecycle-cleanup.json"),
            "The archive write must land in the current extra/ directory before disposal.");

        progressRun.Dispose();

        Assert.False(fs.FileExists("root/current/extra/lifecycle-cleanup.json"),
            "ProgressRun disposal must remove extra/ files written to current/.");
        Assert.False(fs.DirectoryExists("root/current/extra"),
            "ProgressRun disposal must remove the current extra/ directory.");
    }

    [Fact]
    public void ProgressRun_Dispose_Twice_IsIdempotent()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        var progressRun = ctx.EnsureProgressRun();
        progressRun.Dispose();

        var ex = Record.Exception(() => progressRun.Dispose());
        Assert.Null(ex);
    }

    [Fact]
    public void ProgressRun_AfterDispose_ForegroundSession_IsNull()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();
        var progressRun = ctx.EnsureProgressRun();

        Assert.NotNull(progressRun.SessionManager.ForegroundSession);

        progressRun.Dispose();

        Assert.Null(progressRun.SessionManager.ForegroundSession);
    }

    [Fact]
    public void ProgressRun_AfterDispose_SessionManagerKeys_IsEmpty()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();
        ctx.Runtime.SessionManager.CreateBackgroundSession("bg", "bg_level");

        var progressRun = ctx.EnsureProgressRun();
        Assert.NotEmpty(progressRun.SessionManager.Keys);

        progressRun.Dispose();

        Assert.Empty(progressRun.SessionManager.Keys);
    }

    [Fact]
    public void ProgressRun_AfterDispose_ProgressBlackboard_IsCleared()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();
        ctx.StateFacet.ProgressBlackboard!.SetValue("key", "value");

        var progressRun = ctx.EnsureProgressRun();
        progressRun.Dispose();

        var (found, _) = progressRun.ProgressBlackboard.TryGet<string>("key");
        Assert.False(found);
    }

    [Fact]
    public void ProgressRun_Dispose_SafeEvenWhenNoCurrentDirectory()
    {
        var (ctx, fs) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        var progressRun = ctx.EnsureProgressRun();
        ctx.Save.RequestSaveGame("temp");
        ctx.FlushFrame();
        Assert.True(fs.DirectoryExists("root/current"),
            "The save must create current/ before the scenario removes it.");

        // Scenario under test: current/ is already gone when Dispose runs
        // (removed outside the run), so directory teardown must tolerate the
        // missing path instead of failing the whole disposal.
        fs.DeleteDirectory("root/current");
        Assert.False(fs.DirectoryExists("root/current"));

        var ex = Record.Exception(() => progressRun.Dispose());

        Assert.Null(ex);
        Assert.False(fs.DirectoryExists("root/current"));
    }

    [Fact]
    public void ProgressRun_Dispose_StateMachineContainerClear_DoesNotThrow()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        var progressRun = ctx.EnsureProgressRun();

        var ex = Record.Exception(() => progressRun.Dispose());
        Assert.Null(ex);
    }

    [Fact]
    public void ProgressRun_Dispose_SessionTearDownThrows_ProgressStateStillReleased()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        var progressRun = ctx.EnsureProgressRun();
        progressRun.ProgressBlackboard.SetValue("key", "value");

        var fg = (SessionRun)progressRun.SessionManager.ForegroundSession!;
        fg.Disposing += () => throw new InvalidOperationException("subscriber failure");

        Assert.Throws<InvalidOperationException>(() => progressRun.Dispose());

        // Session teardown failed mid-way, but the progress-level state must
        // still be released and the dispose state committed (try/finally).
        var (found, _) = progressRun.ProgressBlackboard.TryGet<string>("key");
        Assert.False(found);
        var second = Record.Exception(() => progressRun.Dispose());
        Assert.Null(second);
    }

    [Fact]
    public void ProgressRun_Dispose_SessionTearDownThrows_CurrentDirectoryStillDeleted()
    {
        var (ctx, fs) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();

        var progressRun = ctx.EnsureProgressRun();
        fs.SeedFile("root/current/progress.json", "{}");

        var fg = (SessionRun)progressRun.SessionManager.ForegroundSession!;
        fg.Disposing += () => throw new InvalidOperationException("subscriber failure");

        Assert.Throws<InvalidOperationException>(() => progressRun.Dispose());

        // The session teardown failure must not skip directory cleanup;
        // every Dispose step runs independently.
        Assert.False(fs.DirectoryExists("root/current"));
    }

    [Fact]
    public void ProgressRun_Dispose_PopHookThrows_ProgressStateStillReleasedAndFlagCommitted()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext(world =>
        {
            world.StrategyPool.Register(() => new DisposeSemanticsTestInfrastructure.PopHookThrowsPushStrategy());
            world.StrategyPool.Register(() => new DisposeSemanticsTestInfrastructure.PopHookThrowsPopStrategy());
        });

        var progressRun = ctx.EnsureProgressRun();
        progressRun.ProgressBlackboard.SetValue("key", "value");
        var machines = progressRun.GetProgressStateMachines();
        machines.CreateOrGet("machine",
            DisposeSemanticsTestInfrastructure.PopHookThrowsPushIndex,
            DisposeSemanticsTestInfrastructure.PopHookThrowsPopIndex).Push("state");

        Assert.Throws<InvalidOperationException>(() => progressRun.Dispose());

        // The pop hook threw while the quit pop was running, but the
        // progress-level state machines and blackboard must still be
        // released and the disposed flag committed.
        var (found, _) = progressRun.ProgressBlackboard.TryGet<string>("key");
        Assert.False(found);
        Assert.False(machines.TryGet("machine", out _));
        Assert.Null(Record.Exception(() => progressRun.Dispose()));
    }

    [Fact]
    public void ProgressRun_Dispose_BeforeQuitCannotExtendSessionSet()
    {
        var host = new FullMemorySndSceneHost(new TestLogger());
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext(
            world => world.RegisterStrategy(
                () => new DisposeSemanticsTestInfrastructure.BeforeQuitCreatesSessionStrategy()),
            host);
        host.BindWorld(ctx.Runtime.SndWorld);

        var progressRun = ctx.EnsureProgressRun();
        var foreground = (SessionRun)progressRun.SessionManager.ForegroundSession!;
        foreground.Spawn(DisposeSemanticsTestInfrastructure.CreateMetaWithIndex(
            "late_session_creator",
            DisposeSemanticsTestInfrastructure.BeforeQuitCreatesSessionStrategyIndex));

        var exception = Assert.Throws<InvalidOperationException>(() => progressRun.Dispose());

        Assert.Contains("during teardown", exception.Message, StringComparison.Ordinal);
        Assert.Empty(ctx.Runtime.SessionManager.Keys);
    }

    [Fact]
    public void LoadAndMountForeground_LevelConflict_LeavesExistingForeground()
    {
        var (ctx, _) = DisposeSemanticsTestInfrastructure.CreateForegroundContext();
        var progressRun = ctx.EnsureProgressRun();
        ctx.Runtime.SessionManager.CreateBackgroundSession("conflict", "conflicting_level");

        var exception = Assert.Throws<InvalidOperationException>(
            () => progressRun.LoadAndMountForeground("conflicting_level"));

        Assert.Contains("already manages", exception.Message, StringComparison.Ordinal);
        Assert.NotNull(progressRun.SessionManager.ForegroundSession);
        Assert.Equal("test_level", progressRun.SessionManager.ForegroundSession!.LevelId);
    }
}
