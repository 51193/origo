using System;
using Origo.Core.Abstractions.Entity;
using Origo.Core.DataSource;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Regression coverage for the BeforeSave archive write window. A direct
///     write during the hook must be included in the snapshot; a context
///     retained past the hook must not be able to write to the live
///     current/extra directory after the snapshot is installed.
/// </summary>
public class BeforeSaveArchiveWriteWindowTests
{
    private const string _directWriteIndex = "test.before_save.archive_direct";
    private const string _deferredWriteIndex = "test.before_save.archive_deferred";

    [Fact]
    public void BeforeSave_DirectArchiveWrite_IsInSnapshot()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new DirectArchiveWriteStrategy())
            .Build();
        harness.SpawnEntity("direct_probe", [_directWriteIndex]);

        harness.Context.Save.RequestSaveGame("direct_save");
        harness.Context.FlushFrame();

        Assert.True(harness.FileSystem.Exists("root/save_direct_save/extra/during.json"));
        Assert.True(harness.FileSystem.Exists("root/current/extra/during.json"));
    }

    [Fact]
    public void BeforeSave_RetainedContextWrite_AfterSnapshot_ThrowsAndDoesNotWrite()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new DeferredArchiveWriteStrategy())
            .Build();
        harness.SpawnEntity("deferred_probe", [_deferredWriteIndex]);

        harness.Context.Save.RequestSaveGame("deferred_save");
        harness.Context.FlushFrame();

        // The hook queued a business-deferred write. It runs on the next frame,
        // after the save workflow installed the snapshot and released the
        // BeforeSave guard; the retained view must fail fast.
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("BeforeSave hook", ex.Message, StringComparison.Ordinal);
        Assert.False(harness.FileSystem.Exists("root/current/extra/late.json"));
        Assert.False(harness.FileSystem.Exists("root/save_deferred_save/extra/late.json"));
    }

    [StrategyIndex(_directWriteIndex)]
    private sealed class DirectArchiveWriteStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            ctx.ArchiveFiles.WriteFile("during.json", DataSourceNode.CreateObject());
    }

    [StrategyIndex(_deferredWriteIndex)]
    private sealed class DeferredArchiveWriteStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            ctx.EnqueueBusinessDeferred(() =>
                ctx.ArchiveFiles.WriteFile("late.json", DataSourceNode.CreateObject()));
        }
    }
}
