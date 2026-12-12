using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Snd;
using Origo.Core.DataSource;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public class StrategyTestScenarioTests
{
    [Fact]
    public void Process_ModifiesDataAcrossFrames()
    {
        var harness = StrategyTestScenario
            .For<DamageStrategy>("test.damage")
            .WithData("hp", 100)
            .WithData("dps", 10.0)
            .Build();

        harness.RunFrames(5, 1.0);

        Assert.Equal(50, harness.GetEntityData<int>("hp"));
    }

    [Fact]
    public void RunFrame_ExecutesDeferredActions()
    {
        var harness = StrategyTestScenario
            .For<DeferredActionStrategy>("test.deferred")
            .Build();

        harness.RunFrame();

        Assert.Equal(1, harness.DeferredActionCount);
        Assert.Equal(42, harness.GetEntityData<int>("deferred_flag"));
    }

    [Fact]
    public void Build_CallsAfterSpawn()
    {
        var harness = StrategyTestScenario
            .For<AfterSpawnInitStrategy>(TestStrategyIndices.AfterSpawnInit)
            .Build();

        Assert.Equal(200, harness.GetEntityData<int>("max_hp"));
    }


    [Fact]
    public void HookViews_AreDistinctPhaseProjections()
    {
        var harness = StrategyTestScenario.For<NopStrategy>("test.nop").Build();
        var views = harness.HookViews;

        Assert.False(views.BeforeSave is IStrategyContext);
        Assert.False(views.BeforeQuit is IStrategyContext);
        Assert.False(views.Strategy is IBeforeSaveContext);
        Assert.False(views.BeforeQuit is IBeforeSaveContext);
        Assert.False(views.Strategy is IBeforeQuitContext);
        Assert.False(views.BeforeSave is IBeforeQuitContext);
    }

    [Fact]
    public void HookViews_ContentIsReadOnlyProjection()
    {
        var harness = StrategyTestScenario.For<NopStrategy>("test.nop").Build();
        var views = harness.HookViews;

        Assert.False(views.Strategy.Content is ISndTemplateAccess);
        Assert.False(views.BeforeSave.Content is ISndTemplateAccess);
        Assert.False(views.BeforeQuit.Content is ISndTemplateAccess);
        Assert.IsType<StrategyContentReadAccess>(views.Strategy.Content);
        Assert.IsType<StrategyContentReadAccess>(views.BeforeSave.Content);
        Assert.IsType<StrategyContentReadAccess>(views.BeforeQuit.Content);
    }

    [Fact]
    public void TriggerBeforeSave_EnforcesArchiveWriteWindow()
    {
        BeforeSaveWindowStrategy.Reset();
        var harness = StrategyTestScenario
            .For<BeforeSaveWindowStrategy>("test.before_save_window")
            .Build();

        harness.TriggerBeforeSave();

        Assert.True(BeforeSaveWindowStrategy.WroteInsideWindow);
        var retained = BeforeSaveWindowStrategy.Retained
                       ?? throw new InvalidOperationException("No retained BeforeSave view.");
        AssertWindowClosed(() =>
            retained.ArchiveFiles.WriteFile("late.json", DataSourceNode.CreateObject()));
        AssertWindowClosed(() => retained.ArchiveFiles.WriteObject("late_obj.json", 42));
        AssertWindowClosed(() => retained.ArchiveFiles.DeleteFile("keep.json"));
    }

    [Fact]
    public void TriggerBeforeSave_RejectsRetainedViewDuringSubsequentBeforeSaveWindow()
    {
        CrossPassBeforeSaveWindowStrategy.Reset();
        var harness = StrategyTestScenario
            .For<CrossPassBeforeSaveWindowStrategy>("test.before_save_cross_pass")
            .Build();

        AssertWindowClosed(() =>
            harness.HookViews.BeforeSave.ArchiveFiles.WriteFile("unopened.json", DataSourceNode.CreateObject()));

        harness.TriggerBeforeSave();
        harness.TriggerBeforeSave();

        Assert.True(CrossPassBeforeSaveWindowStrategy.RejectedStaleViewInSecondPass);
        Assert.Equal(2, harness.GetEntityData<int>("pass_2_value"));
    }

    private static void AssertWindowClosed(Action action)
    {
        var ex = Assert.Throws<InvalidOperationException>(action);
        Assert.Contains("BeforeSave hook", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SystemBlackboardConfig_IsAccessible()
    {
        var harness = StrategyTestScenario
            .For<BlackboardReaderStrategy>(TestStrategyIndices.BlackboardReader)
            .WithSystemConfig("game.difficulty", "hard")
            .Build();

        harness.RunFrame();

        Assert.Equal("hard", harness.GetEntityData<string>("difficulty"));
    }

    [Fact]
    public void ProgressBlackboardConfig_IsAccessible()
    {
        var harness = StrategyTestScenario
            .For<ProgressBlackboardReaderStrategy>("test.progress_reader")
            .WithProgressConfig("level", 5)
            .Build();

        harness.RunFrame();

        Assert.Equal(5, harness.GetEntityData<int>("current_level"));
    }

    [Fact]
    public void SessionBlackboardConfig_IsAccessible()
    {
        var harness = StrategyTestScenario
            .For<SessionBlackboardReaderStrategy>("test.session_reader")
            .WithSessionConfig("paused", false)
            .Build();

        harness.RunFrame();

        Assert.False(harness.GetEntityData<bool>("is_paused"));
    }

    [Fact]
    public void EntityName_DefaultsAndCanBeOverridden()
    {
        var defaultHarness = StrategyTestScenario
            .For<NopStrategy>(TestStrategyIndices.Noop)
            .Build();

        Assert.Equal("__test_entity__", defaultHarness.Entity.Name);

        var namedHarness = StrategyTestScenario
            .For<NopStrategy>(TestStrategyIndices.Noop)
            .WithEntityName("MyPlayer")
            .Build();

        Assert.Equal("MyPlayer", namedHarness.Entity.Name);
    }

    [Fact]
    public void Template_CanBeRegisteredAndCloned()
    {
        var templateMeta = new SndMetaData
        {
            Name = "EnemyTemplate",
            DataMetaData = new DataMetaData
            {
                Pairs = new Dictionary<string, TypedData>
                {
                    ["type"] = new TypedData(TypedData.KindMap.String, 0, "goblin")
                }
            }
        };

        var harness = StrategyTestScenario
            .For<TemplateCloneStrategy>("test.template_clone")
            .WithTemplate("enemy_template", templateMeta)
            .Build();

        harness.RunFrame();

        Assert.Equal("GoblinKing", harness.GetEntityData<string>("cloned_name"));
        Assert.Equal("goblin", harness.GetEntityData<string>("cloned_type"));
    }

    [Fact]
    public void TriggerLifecycleHooks_ExecuteStrategyHooks()
    {
        var harness = StrategyTestScenario
            .For<LifecycleRecordingStrategy>(TestStrategyIndices.Lifecycle)
            .Build();

        harness.TriggerAfterLoad();
        harness.TriggerBeforeSave();
        harness.TriggerBeforeQuit();

        Assert.Equal(3, harness.GetEntityData<int>("hook_count"));
    }

    [Fact]
    public void MultipleFrames_AccumulateCorrectly()
    {
        var harness = StrategyTestScenario
            .For<FrameCounterStrategy>(TestStrategyIndices.FrameCounter)
            .Build();

        harness.RunFrames(100);

        Assert.Equal(100, harness.GetEntityData<int>("frame_count"));
    }

    [Fact]
    public void For_EmptyStrategyIndex_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            StrategyTestScenario.For<NopStrategy>(""));
    }

    [Fact]
    public void TryGetEntityData_ReturnsFalseForMissingKey()
    {
        var harness = StrategyTestScenario
            .For<NopStrategy>(TestStrategyIndices.Noop)
            .Build();

        var (found, value) = harness.TryGetEntityData<int>("missing");

        Assert.False(found);
        Assert.Equal(default, value);
    }

    [Fact]
    public void TryGetEntityData_ReturnsTrueForExistingKey()
    {
        var harness = StrategyTestScenario
            .For<AfterSpawnInitStrategy>(TestStrategyIndices.AfterSpawnInit)
            .Build();

        var (found, value) = harness.TryGetEntityData<int>("max_hp");

        Assert.True(found);
        Assert.Equal(200, value);
    }

    [Fact]
    public void TryGetEntityData_ReturnsFalseForTypeMismatch()
    {
        var harness = StrategyTestScenario
            .For<AfterSpawnInitStrategy>(TestStrategyIndices.AfterSpawnInit)
            .Build();

        var (found, _) = harness.TryGetEntityData<string>("max_hp");

        Assert.False(found);
    }

    [Fact]
    public void WithEntityName_EmptyString_UsesDefault()
    {
        var harness = StrategyTestScenario
            .For<NopStrategy>(TestStrategyIndices.Noop)
            .WithEntityName("  ")
            .Build();

        Assert.Equal("__test_entity__", harness.Entity.Name);
    }

    [Fact]
    public void WithTemplate_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            StrategyTestScenario
                .For<NopStrategy>(TestStrategyIndices.Noop)
                .WithTemplate("key", null!));
    }

    // ── Test strategies ────────────────────────────────────────────────────

    [StrategyIndex("test.damage")]
    private sealed class DamageStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (foundHp, hp) = entity.TryGetData<int>("hp");
            if (!foundHp) return;
            var dps = entity.TryGetData<double>("dps").value;
            hp -= (int)(dps * delta);
            entity.SetData("hp", hp);
        }
    }

    [StrategyIndex("test.deferred")]
    private sealed class DeferredActionStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) =>
            ctx.EnqueueBusinessDeferred(() => entity.SetData("deferred_flag", 42));
    }

    [StrategyIndex(TestStrategyIndices.AfterSpawnInit)]
    private sealed class AfterSpawnInitStrategy : LifecycleStrategyBase
    {
        public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx) => entity.SetData("max_hp", 200);
    }


    [StrategyIndex(TestStrategyIndices.BlackboardReader)]
    private sealed class BlackboardReaderStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (found, difficulty) = ctx.SystemBlackboard.TryGet<string>("game.difficulty");
            if (found)
                entity.SetData("difficulty", difficulty);
        }
    }

    [StrategyIndex("test.progress_reader")]
    private sealed class ProgressBlackboardReaderStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (found, level) = ctx.ProgressBlackboard!.TryGet<int>("level");
            if (found)
                entity.SetData("current_level", level);
        }
    }

    [StrategyIndex("test.session_reader")]
    private sealed class SessionBlackboardReaderStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (found, paused) = entity.OwningSession.SessionBlackboard.TryGet<bool>("paused");
            if (found)
                entity.SetData("is_paused", paused);
        }
    }

    [StrategyIndex("test.template_clone")]
    private sealed class TemplateCloneStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var clone = ctx.Content.CloneTemplate("enemy_template", "GoblinKing");
            entity.SetData("cloned_name", clone.Name);
            var (found, type) = clone.DataMetaData!.Pairs.TryGetValue("type", out var td)
                ? (true, td.TryGetString(out var s) ? s : null)
                : (false, null);
            if (found)
                entity.SetData("cloned_type", type);
        }
    }

    [StrategyIndex(TestStrategyIndices.Lifecycle)]
    private sealed class LifecycleRecordingStrategy : LifecycleStrategyBase
    {
        public override void AfterLoad(ISndEntity entity, IStrategyContext ctx)
        {
            var (found, count) = entity.TryGetData<int>("hook_count");
            entity.SetData("hook_count", found ? count + 1 : 1);
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            var (found, count) = entity.TryGetData<int>("hook_count");
            entity.SetData("hook_count", found ? count + 1 : 1);
        }

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        {
            var (found, count) = entity.TryGetData<int>("hook_count");
            entity.SetData("hook_count", found ? count + 1 : 1);
        }
    }

    [StrategyIndex(TestStrategyIndices.FrameCounter)]
    private sealed class FrameCounterStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            var (found, count) = entity.TryGetData<int>("frame_count");
            entity.SetData("frame_count", found ? count + 1 : 1);
        }
    }

    [StrategyIndex(TestStrategyIndices.Noop)]
    private sealed class NopStrategy : LifecycleStrategyBase
    {
    }

    [StrategyIndex("test.before_save_window")]
    private sealed class BeforeSaveWindowStrategy : LifecycleStrategyBase
    {
        private static readonly AsyncLocal<IBeforeSaveContext?> _retained = new();
        private static readonly AsyncLocal<bool> _wroteInsideWindow = new();

        public static IBeforeSaveContext? Retained => _retained.Value;

        public static bool WroteInsideWindow => _wroteInsideWindow.Value;

        public static void Reset()
        {
            _retained.Value = null;
            _wroteInsideWindow.Value = false;
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            _retained.Value = ctx;
            ctx.ArchiveFiles.WriteFile("window.json", DataSourceNode.CreateObject());
            ctx.ArchiveFiles.WriteFile("keep.json", DataSourceNode.CreateObject());
            ctx.ArchiveFiles.WriteObject("window_obj.json", 42);
            ctx.ArchiveFiles.DeleteFile("window.json");
            _wroteInsideWindow.Value = true;
        }
    }

    [StrategyIndex("test.before_save_cross_pass")]
    private sealed class CrossPassBeforeSaveWindowStrategy : LifecycleStrategyBase
    {
        private static readonly AsyncLocal<IBeforeSaveContext?> _firstPassView = new();
        private static readonly AsyncLocal<bool> _rejectedStaleViewInSecondPass = new();

        public static bool RejectedStaleViewInSecondPass => _rejectedStaleViewInSecondPass.Value;

        public static void Reset()
        {
            _firstPassView.Value = null;
            _rejectedStaleViewInSecondPass.Value = false;
        }

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            if (_firstPassView.Value is null)
            {
                _firstPassView.Value = ctx;
                ctx.ArchiveFiles.WriteObject("pass.json", 1);
                return;
            }

            var stale = _firstPassView.Value;
            AssertWindowClosed(() =>
                stale.ArchiveFiles.WriteFile("stale.json", DataSourceNode.CreateObject()));
            AssertWindowClosed(() => stale.ArchiveFiles.WriteObject("stale_obj.json", 99));
            AssertWindowClosed(() => stale.ArchiveFiles.DeleteFile("pass.json"));

            Assert.Equal(1, stale.ArchiveFiles.ReadObject<int>("pass.json"));
            ctx.ArchiveFiles.WriteObject("pass.json", 2);
            entity.SetData("pass_2_value", ctx.ArchiveFiles.ReadObject<int>("pass.json"));
            _rejectedStaleViewInSecondPass.Value = true;
        }
    }
}
