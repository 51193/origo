using System;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.DataSource;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Real-context coverage for the production hook views. These tests go
///     through SndContext rather than the StrategyTestContext double, so a
///     broken delegation in a view is caught.
/// </summary>
public class HookContextViewTests
{
    private const string _saveIndex = "test.hook_context.request_save";
    private const string _autoSaveIndex = "test.hook_context.request_save_auto";
    private const string _autoNullSaveIndex = "test.hook_context.request_save_auto_null";
    private const string _readIndex = "test.hook_context.read_capabilities";
    private const string _quitReadIndex = "test.hook_context.quit_read";

    [Fact]
    public void ProcessHook_RequestSaveGame_IsApplied()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new RequestSaveStrategy())
            .Build();
        harness.SpawnEntity("save_probe", [_saveIndex]);

        harness.DriveFrame();

        Assert.Contains("hook_request_save", harness.Context.Save.ListSaves());
    }

    [Fact]
    public void ProcessHook_RequestSaveGameAuto_IsApplied()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new RequestSaveAutoStrategy())
            .Build();
        harness.SpawnEntity("auto_save_probe", [_autoSaveIndex]);

        harness.DriveFrame();

        Assert.Contains("hook_auto_save", harness.Context.Save.ListSaves());
    }

    [Fact]
    public void ProcessHook_RequestSaveGameAuto_WithNullId_GeneratesId()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new RequestSaveAutoNullStrategy())
            .Build();
        harness.SpawnEntity("auto_null_probe", [_autoNullSaveIndex]);

        harness.DriveFrame();

        var saves = harness.Context.Save.ListSaves();
        var saveId = Assert.Single(saves);
        Assert.Equal(saveId, harness.GetEntityData<string>("auto_null_probe", "auto_save_id"));
    }

    [Fact]
    public void ProcessHook_ReadCapabilities_AreAvailable()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new ReadCapabilitiesStrategy())
            .Build();
        harness.FileSystem.SeedFile("res://levels/hook_context_list.json", "[]");
        harness.SpawnEntity("read_probe", [_readIndex]);

        harness.DriveFrame();

        Assert.Equal("ok", harness.GetEntityData<string>("read_probe", "hook_context_read"));
    }

    [Fact]
    public void BeforeQuitHook_ReadCapabilities_AreAvailable()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new QuitReadStrategy())
            .Build();
        harness.SpawnEntity("quit_probe", [_quitReadIndex]);

        harness.Context.Shutdown();

        Assert.Equal("ok", QuitReadStrategy.Result);
    }

    [StrategyIndex(_saveIndex)]
    private sealed class RequestSaveStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (requested, _) = entity.TryGetData<bool>("save_requested");
            if (requested)
                return;

            entity.SetData("save_requested", true);
            ctx.RequestSaveGame("hook_request_save");
        }
    }

    [StrategyIndex(_autoSaveIndex)]
    private sealed class RequestSaveAutoStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (requested, _) = entity.TryGetData<bool>("save_requested");
            if (requested)
                return;

            entity.SetData("save_requested", true);
            _ = ctx.RequestSaveGameAuto("hook_auto_save");
        }
    }

    [StrategyIndex(_readIndex)]
    private sealed class ReadCapabilitiesStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (done, _) = entity.TryGetData<bool>("hook_context_done");
            if (done)
                return;

            using var node = ctx.Content.ReadFile("entry.json");
            var metaList = ctx.Content.LoadMetaListFromFile("res://levels/hook_context_list.json");
            var ok = ctx.ProgressStateMachines is not null
                     && ctx.SystemBlackboard is not null
                     && ctx.ProgressBlackboard is not null
                     && ctx.Content.FileExists("entry.json")
                     && node.Kind == DataSourceNodeKind.Map
                     && metaList.Count == 0
                     && !ctx.ArchiveFiles.FileExists("missing.json");
            entity.SetData("hook_context_done", true);
            entity.SetData("hook_context_read", ok ? "ok" : "failed");
        }
    }

    [StrategyIndex(_quitReadIndex)]
    private sealed class QuitReadStrategy : LifecycleStrategyBase
    {
        private static readonly AsyncLocal<string?> _result = new();

        public static string? Result => _result.Value;

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        {
            using var node = ctx.Content.ReadFile("entry.json");
            _result.Value = node.Kind == DataSourceNodeKind.Map
                            && ctx.Content.FileExists("entry.json")
                            && !ctx.ArchiveFiles.FileExists("missing.json")
                ? "ok"
                : "failed";
        }
    }

    [StrategyIndex(_autoNullSaveIndex)]
    private sealed class RequestSaveAutoNullStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (requested, _) = entity.TryGetData<bool>("save_requested");
            if (requested)
                return;

            entity.SetData("save_requested", true);
            entity.SetData("auto_save_id", ctx.RequestSaveGameAuto());
        }
    }
}
