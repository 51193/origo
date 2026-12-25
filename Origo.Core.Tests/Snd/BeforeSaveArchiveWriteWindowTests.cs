using System;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.DataSource;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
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
    private const string _retainedReadIndex = "test.before_save.archive_retained_read";
    private const string _guardedWriteIndex = "test.before_save.archive_guarded";
    private const string _retainedWriteIndex = "test.before_save.archive_retained_write";
    private const string _lateWriterIndex = "test.before_save.archive_late_writer";
    private const string _capabilityIndex = "test.before_save.capability_probe";

    [Fact]
    public void BeforeSave_DirectArchiveWrite_IsInSnapshot()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new DirectArchiveWriteStrategy())
            .Build();
        harness.SpawnEntity("direct_probe", [_directWriteIndex]);

        harness.Context.Save.RequestSaveGame("direct_save");
        harness.Context.FlushFrame();

        Assert.True(harness.FileSystem.FileExists("root/save_direct_save/extra/during.json"));
        Assert.True(harness.FileSystem.FileExists("root/current/extra/during.json"));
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
        Assert.False(harness.FileSystem.FileExists("root/current/extra/late.json"));
        Assert.False(harness.FileSystem.FileExists("root/save_deferred_save/extra/late.json"));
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

    [Fact]
    public void BeforeSave_BackgroundSessionArchiveWrite_IsInSnapshot()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new DirectArchiveWriteStrategy())
            .Build();
        var background = harness.CreateBackgroundSession("bg_probe", "bg_probe_level");
        background.Spawn(new SndMetaFluentBuilder("bg_probe_entity")
            .AddLifecycleStrategy(_directWriteIndex)
            .Build());

        harness.Context.Save.RequestSaveGame("bg_save");
        harness.Context.FlushFrame();

        Assert.True(harness.FileSystem.FileExists("root/save_bg_save/extra/during.json"));
        Assert.True(harness.FileSystem.FileExists("root/current/extra/during.json"));
    }

    [Fact]
    public void BeforeSave_RetainedViewRead_AfterWindow_IsAllowed()
    {
        RetainedReadStrategy.Reset();
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new RetainedReadStrategy())
            .Build();
        harness.SpawnEntity("retained_probe", [_retainedReadIndex]);

        harness.Context.Save.RequestSaveGame("retained_save");
        harness.Context.FlushFrame();
        Assert.True(harness.FileSystem.FileExists("root/save_retained_save/extra/retained.json"));

        // The write window is closed, but reads stay available through the
        // retained BeforeSave view.
        harness.DriveFrame();
        Assert.Equal("ok", harness.GetEntityData<string>("retained_probe", "retained_read"));
    }

    [Fact]
    public void BeforeSave_RetainedWriteObject_AndDelete_AfterWindow_Throw()
    {
        GuardedArchiveWriteStrategy.Reset();
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new GuardedArchiveWriteStrategy())
            .Build();
        harness.SpawnEntity("guarded_probe", [_guardedWriteIndex]);

        harness.Context.Save.RequestSaveGame("guarded_save");
        harness.Context.FlushFrame();
        Assert.True(harness.FileSystem.FileExists("root/save_guarded_save/extra/guarded.json"));

        var retained = GuardedArchiveWriteStrategy.Retained
                       ?? throw new InvalidOperationException("No retained BeforeSave view.");
        var writeEx = Assert.Throws<InvalidOperationException>(() =>
            retained.ArchiveFiles.WriteObject("late_obj.json", 42));
        Assert.Contains("BeforeSave hook", writeEx.Message, StringComparison.Ordinal);
        var deleteEx = Assert.Throws<InvalidOperationException>(() =>
            retained.ArchiveFiles.DeleteFile("guarded.json"));
        Assert.Contains("BeforeSave hook", deleteEx.Message, StringComparison.Ordinal);
        Assert.True(harness.FileSystem.FileExists("root/current/extra/guarded.json"));
    }

    private static readonly AsyncLocal<IBeforeSaveContext?> _retainedReadContext = new();
    private static readonly AsyncLocal<IBeforeSaveContext?> _guardedArchiveWriteContext = new();
    private static readonly AsyncLocal<IBeforeSaveContext?> _retainedWriteContext = new();

    [StrategyIndex(_retainedReadIndex)]
    private sealed class RetainedReadStrategy : LifecycleStrategyBase
    {
        public static void Reset() => _retainedReadContext.Value = null;

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            _retainedReadContext.Value = ctx;
            ctx.ArchiveFiles.WriteFile("retained.json", DataSourceNode.CreateObject());
        }

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            if (_retainedReadContext.Value is not { } retained)
                return;

            entity.SetData(
                "retained_read",
                retained.ArchiveFiles.FileExists("retained.json") ? "ok" : "missing");
            _retainedReadContext.Value = null;
        }
    }

    [StrategyIndex(_guardedWriteIndex)]
    private sealed class GuardedArchiveWriteStrategy : LifecycleStrategyBase
    {
        public static IBeforeSaveContext? Retained => _guardedArchiveWriteContext.Value;

        public static void Reset() => _guardedArchiveWriteContext.Value = null;

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            _guardedArchiveWriteContext.Value = ctx;
            ctx.ArchiveFiles.WriteFile("guarded.json", DataSourceNode.CreateObject());
        }
    }

    [Fact]
    public void BeforeSave_RetainedViewWrite_InLaterSaveWindow_Throws()
    {
        RetainedWriteStrategy.Reset();
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new RetainedWriteStrategy())
            .WithStrategy(() => new LateWriterStrategy())
            .Build();
        harness.SpawnEntity("holder", [_retainedWriteIndex]);

        harness.Context.Save.RequestSaveGame("first_save");
        harness.Context.FlushFrame();

        harness.RequestKillEntity("holder");
        harness.DriveFrame();

        harness.SpawnEntity("late_writer", [_lateWriterIndex]);
        harness.Context.Save.RequestSaveGame("second_save");
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("BeforeSave hook", ex.Message, StringComparison.Ordinal);
        Assert.False(harness.FileSystem.FileExists("root/save_second_save/extra/stale.json"));
    }

    [Fact]
    public void BeforeSave_ContentAndArchiveReadWrite_AreAvailable()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new CapabilityProbeStrategy())
            .Build();
        harness.FileSystem.SeedFile("res://maps/hook_templates.map", "probe: res://templates/probe.json");
        harness.FileSystem.SeedFile("res://templates/probe.json", """
            {
                "name": "ProbeTemplate",
                "node": { "pairs": {} },
                "strategy": { "lifecycle_indices": [] },
                "data": { "pairs": {} }
            }
            """);
        harness.FileSystem.SeedFile("res://levels/hook_meta.json", "[]");
        ((ISndContext)harness.Context).Content.Template.LoadTemplates("res://maps/hook_templates.map");
        harness.SpawnEntity("capability_probe", [_capabilityIndex]);

        harness.Context.Save.RequestSaveGame("capability_save");
        harness.Context.FlushFrame();

        Assert.Equal("ok", harness.GetEntityData<string>("capability_probe", "capability_result"));
        Assert.True(harness.FileSystem.FileExists("root/save_capability_save/extra/typed.json"));
        Assert.False(harness.FileSystem.FileExists("root/save_capability_save/extra/during.json"));
    }

    [StrategyIndex(_retainedWriteIndex)]
    private sealed class RetainedWriteStrategy : LifecycleStrategyBase
    {
        public static IBeforeSaveContext? Retained => _retainedWriteContext.Value;

        public static void Reset() => _retainedWriteContext.Value = null;

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) => _retainedWriteContext.Value = ctx;
    }

    [StrategyIndex(_lateWriterIndex)]
    private sealed class LateWriterStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            RetainedWriteStrategy.Retained!.ArchiveFiles.WriteFile("stale.json", DataSourceNode.CreateObject());
    }

    [StrategyIndex(_capabilityIndex)]
    private sealed class CapabilityProbeStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            ctx.ArchiveFiles.WriteFile("during.json", DataSourceNode.CreateObject());
            ctx.ArchiveFiles.WriteObject("typed.json", 42);
            using var written = ctx.ArchiveFiles.ReadFile("during.json");
            var typed = ctx.ArchiveFiles.ReadObject<int>("typed.json");
            var clone = ctx.Content.CloneTemplate("probe", "Cloned");
            using var listNode = ctx.Content.ReadFile("res://levels/hook_meta.json");
            var resolved = ctx.Content.ResolveMetaListFromJsonArray(listNode);
            var loaded = ctx.Content.LoadMetaListFromFile("res://levels/hook_meta.json");
            ctx.ArchiveFiles.DeleteFile("during.json");

            entity.SetData(
                "capability_result",
                written.Kind == DataSourceNodeKind.Map
                && typed == 42
                && clone.Name == "Cloned"
                && resolved.Count == 0
                && loaded.Count == 0
                    ? "ok"
                    : "failed");
        }
    }
}
