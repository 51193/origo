using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Save.Storage;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;

namespace Origo.Core.Tests;

internal static class DisposeSemanticsTestInfrastructure
{
    public const string BeforeSaveStrategyIndex = "dispose_sem.before_save";
    public const string BeforeQuitStrategyIndex = "dispose_sem.before_quit";
    public const string SessionAccessStrategyIndex = "dispose_sem.session_access";
    public const string ThrowingQuitStrategyIndex = "dispose_sem.throwing_quit";
    public const string BeforeQuitCreatesSessionStrategyIndex = "dispose_sem.before_quit_creates_session";
    public const string PopHookThrowsPushIndex = "dispose_sem.pop_hook_push";
    public const string PopHookThrowsPopIndex = "dispose_sem.pop_hook_throwing";

    public static (SndContext ctx, MemoryFileSystem fs) CreateForegroundContext(
        Action<SndWorld>? configureWorld = null,
        ISndSceneHost? host = null,
        ISaveStorageService? storageService = null,
        ISaveStorageService? initialStorageService = null)
    {
        var logger = new TestLogger();
        host ??= new TestSndSceneHost();
        var fs = new MemoryFileSystem();
        fs.SeedFile("res://entry/entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var tm = new TypeStringMapping();
        var systemBb = new Blackboard.Blackboard();
        var runtime = TestFactory.CreateRuntime(logger, host, tm, systemBb, dataSourceIo);
        configureWorld?.Invoke(runtime.SndWorld);

        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "res://initial",
            "res://entry/entry.json")
        {
            StorageService = storageService,
            InitialStorageService = initialStorageService
        });

        var progressRun = TestFactory.CreateProgressRun(
            "test_save", logger, metaAccess, pathResolver, "root", runtime, ctx,
            storageService: storageService, sharedDataSourceIo: dataSourceIo);
        ctx.SetProgressRun(progressRun);
        progressRun.LoadAndMountForeground("test_level");

        return (ctx, fs);
    }

    public static SndMetaData CreateMeta(string name) =>
        new()
        {
            Name = name,
            NodeMetaData = new NodeMetaData(),
            StrategyMetaData = new StrategyMetaData(),
            DataMetaData = new DataMetaData()
        };

    public static SndMetaData CreateMetaWithIndex(string name, string index) =>
        new()
        {
            Name = name,
            NodeMetaData = new NodeMetaData(),
            StrategyMetaData = new StrategyMetaData { LifecycleIndices = [index] },
            DataMetaData = new DataMetaData()
        };

    private static readonly AsyncLocal<List<string>?> _beforeSaveSpyEvents = new();
    private static readonly AsyncLocal<List<string>?> _beforeQuitSpyEvents = new();
    private static readonly AsyncLocal<List<string>?> _sessionAccessQuitEvents = new();

    [StrategyIndex(BeforeSaveStrategyIndex)]
    public sealed class BeforeSaveSpyStrategy : LifecycleStrategyBase
    {
        public static void Bind(List<string> events) => _beforeSaveSpyEvents.Value = events;

        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            _beforeSaveSpyEvents.Value?.Add($"BeforeSave:{entity.Name}");
    }

    [StrategyIndex(BeforeQuitStrategyIndex)]
    public sealed class BeforeQuitSpyStrategy : LifecycleStrategyBase
    {
        public static void Bind(List<string> events) => _beforeQuitSpyEvents.Value = events;

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) =>
            _beforeQuitSpyEvents.Value?.Add($"BeforeQuit:{entity.Name}");
    }

    [StrategyIndex(SessionAccessStrategyIndex)]
    public sealed class SessionAccessQuitStrategy : LifecycleStrategyBase
    {
        public static void Bind(List<string> events) => _sessionAccessQuitEvents.Value = events;

        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx)
        {
            var session = entity.OwningSession;
            if (session == null) return;

            try
            {
                session.FindByName(entity.Name);
                _sessionAccessQuitEvents.Value?.Add("SceneHostAccess:OK");
            }
            catch (ObjectDisposedException)
            {
                _sessionAccessQuitEvents.Value?.Add("SceneHostAccess:DISPOSED");
            }

            try
            {
                var _ = session.SessionBlackboard;
                _sessionAccessQuitEvents.Value?.Add("BlackboardAccess:OK");
            }
            catch (ObjectDisposedException)
            {
                _sessionAccessQuitEvents.Value?.Add("BlackboardAccess:DISPOSED");
            }
        }
    }

    [StrategyIndex(ThrowingQuitStrategyIndex)]
    public sealed class ThrowingQuitStrategy : LifecycleStrategyBase
    {
        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) =>
            throw new InvalidOperationException("Intentional BeforeQuit failure for testing.");
    }

    [StrategyIndex(BeforeQuitCreatesSessionStrategyIndex)]
    public sealed class BeforeQuitCreatesSessionStrategy : LifecycleStrategyBase
    {
        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) =>
            entity.OwningSession.SessionManager.CreateBackgroundSession("late_session", "late_level");
    }

    [StrategyIndex(PopHookThrowsPushIndex)]
    public sealed class PopHookThrowsPushStrategy : StateMachineStrategyBase
    {
        public override void OnPushRuntime(StateMachineStrategyContext context, IStateMachineContext ctx) { }
    }

    [StrategyIndex(PopHookThrowsPopIndex)]
    public sealed class PopHookThrowsPopStrategy : StateMachineStrategyBase
    {
        public override void OnPopBeforeQuit(StateMachineStrategyContext context, IStateMachineContext ctx) =>
            throw new InvalidOperationException("Intentional OnPopBeforeQuit failure for testing.");
    }
}
