using System;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.DataSource;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Regression tests: saving must keep the on-disk level set consistent
///     with the live payload. Level directories whose sessions no longer
///     exist (e.g. a background session was destroyed) are stale: they must
///     be pruned from <c>current/</c> on the next full save so they are not
///     carried into every subsequent snapshot.
/// </summary>
public class StaleLevelDirectoryCleanupTests
{
    [Fact]
    public void SaveAfterDestroyingBackgroundSession_PrunesStaleLevelDirectory()
    {
        var (ctx, fs) = CreateContext();

        var fg = ctx.EnsureProgressRun().LoadAndMountForeground("level_a");
        fg.Spawn(CreateMeta("A"));

        var bg = ctx.Runtime.SessionManager.CreateBackgroundSession("bg", "level_b");
        bg.Spawn(CreateMeta("B"));

        ctx.Save.RequestSaveGame("001");
        ctx.FlushFrame();

        // Both live sessions' levels are persisted.
        Assert.True(fs.FileExists("root/current/level_level_a/snd_scene.json"));
        Assert.True(fs.FileExists("root/current/level_level_b/snd_scene.json"));

        ctx.Runtime.SessionManager.DestroySession("bg");

        ctx.Save.RequestSaveGame("002");
        ctx.FlushFrame();

        // The destroyed session's level is no longer part of the payload and
        // must not survive in current/ or leak into the new snapshot.
        Assert.True(fs.FileExists("root/current/level_level_a/snd_scene.json"));
        Assert.True(fs.FileExists("root/save_002/level_level_a/snd_scene.json"));
        Assert.False(fs.FileExists("root/current/level_level_b/snd_scene.json"));
        Assert.False(fs.FileExists("root/save_002/level_level_b/snd_scene.json"));
    }

    private static (SndContext ctx, MemoryFileSystem fs) CreateContext()
    {
        var logger = new TestLogger();
        var host = new LiveViewSndSceneHost(logger);
        var fs = new MemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(), new Blackboard.Blackboard(), dataSourceIo);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver,
            "root", "initial", "entry.json"));
        host.BindWorld(runtime.SndWorld);
        host.BindContext(ctx);

        var progressRun = TestFactory.CreateProgressRun(
            "run", logger, metaAccess, pathResolver, "root", runtime, ctx, sharedDataSourceIo: dataSourceIo);
        ctx.SetProgressRun(progressRun);
        return (ctx, fs);
    }

    private static SndMetaData CreateMeta(string name) =>
        new()
        {
            Name = name,
            NodeMetaData = new NodeMetaData(),
            StrategyMetaData = new StrategyMetaData(),
            DataMetaData = new DataMetaData()
        };
}
