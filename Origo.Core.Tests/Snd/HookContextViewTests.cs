using System;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;
using Origo.Core.Runtime.StateMachine;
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
    private const string _readIndex = "test.hook_context.read_capabilities";
    private const string _quitReadIndex = "test.hook_context.quit_read";
    private const string _castIndex = "test.hook_context.cast_probe";

    [Fact]
    public void ProcessHook_CapabilityCasts_AreReadOnly()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new CastProbeStrategy())
            .Build();
        harness.SpawnEntity("cast_probe", [_castIndex]);

        harness.DriveFrame();

        Assert.Equal("ok", harness.GetEntityData<string>("cast_probe", "cast_probe_result"));
    }




    [Fact]
    public void ProcessHook_ReadCapabilities_AreAvailable()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new ReadCapabilitiesStrategy())
            .Build();
        harness.FileSystem.SeedFile("res://levels/hook_context_list.json", "[]");
        harness.FileSystem.SeedFile("res://levels/hook_context_typed.json", "42");
        harness.FileSystem.SeedFile("res://maps/hook_templates.map", "probe: res://templates/probe.json");
        harness.FileSystem.SeedFile("res://templates/probe.json", """
            {
                "name": "ProbeTemplate",
                "node": { "pairs": {} },
                "strategy": { "lifecycle_indices": [] },
                "data": { "pairs": {} }
            }
            """);
        harness.FileSystem.SeedFile("root/current/extra/runtime.json", "42");
        ((ISndContext)harness.Context).Content.Template.LoadTemplates("res://maps/hook_templates.map");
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
        harness.FileSystem.SeedFile("root/current/extra/quit.json", "42");
        harness.SpawnEntity("quit_probe", [_quitReadIndex]);

        harness.Context.Shutdown();

        Assert.Equal("ok", QuitReadStrategy.Result);
    }



    [StrategyIndex(_readIndex)]
    private sealed class ReadCapabilitiesStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var done = entity.TryGetData<bool>("hook_context_done", out _);
            if (done)
                return;

            using var node = ctx.Content.ReadFile("entry.json");
            var metaList = ctx.Content.LoadMetaListFromFile("res://levels/hook_context_list.json");
            using var listNode = ctx.Content.ReadFile("res://levels/hook_context_list.json");
            var resolved = ctx.Content.ResolveMetaListFromJsonArray(listNode);
            var staticTyped = ctx.Content.ReadObject<int>("res://levels/hook_context_typed.json");
            var clone = ctx.Content.CloneTemplate("probe", "Cloned");
            using var archiveNode = ctx.ArchiveFiles.ReadFile("runtime.json");
            var archiveTyped = ctx.ArchiveFiles.ReadObject<int>("runtime.json");
            var ok = ctx.ProgressStateMachines is not null
                     && ctx.SystemBlackboard is not null
                     && ctx.ProgressBlackboard is not null
                     && ctx.Content.FileExists("entry.json")
                     && node.Kind == DataSourceNodeKind.Map
                     && metaList.Count == 0
                     && resolved.Count == 0
                     && staticTyped == 42
                     && clone.Name == "Cloned"
                     && archiveNode.As<int>() == 42
                     && archiveTyped == 42
                     && ctx.GetPendingPersistenceRequestCount() == 0
                     && ctx.IsPersistenceIdle
                     && !ctx.ArchiveFiles.FileExists("missing.json");
            entity.SetData("hook_context_done", true);
            entity.SetData("hook_context_read", ok ? "ok" : "failed");
        }
    }

    [StrategyIndex(_castIndex)]
    private sealed class CastProbeStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var contentIsHost = ctx.Content is ISndTemplateAccess;
            var archiveIsHost = ctx.ArchiveFiles is ISndArchiveFileAccess;
            var machineIsHost = ctx.ProgressStateMachines is StateMachineContainer;
            entity.SetData(
                "cast_probe_result",
                !contentIsHost && !archiveIsHost && !machineIsHost ? "ok" : "leak");
        }
    }

    private static readonly AsyncLocal<string?> _quitReadResult = new();

    [StrategyIndex(_quitReadIndex)]
    private sealed class QuitReadStrategy : LifecycleStrategyBase
    {
        public static string? Result => _quitReadResult.Value;

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        {
            using var node = ctx.Content.ReadFile("entry.json");
            using var archiveNode = ctx.ArchiveFiles.ReadFile("quit.json");
            var archiveTyped = ctx.ArchiveFiles.ReadObject<int>("quit.json");
            _quitReadResult.Value = node.Kind == DataSourceNodeKind.Map
                             && ctx.Content.FileExists("entry.json")
                             && archiveNode.As<int>() == 42
                             && archiveTyped == 42
                             && !ctx.ArchiveFiles.FileExists("missing.json")
                ? "ok"
                : "failed";
        }
    }

}
