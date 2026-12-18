using System;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Logging;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public sealed class ShellApi020ContractTests
{
    [StrategyIndex("test.api020.tag")]
    private sealed class TagStrategy : LifecycleStrategyBase;

    private sealed class SampleRuntimeCache
    {
        public int Hits { get; set; }
    }

    [Fact]
    public void HookContexts_ShareIStrategyReadContext_AndBeforeQuitDoesNotExposeDeferredActions()
    {
        Assert.True(typeof(IStrategyReadContext).IsAssignableFrom(typeof(IStrategyContext)));
        Assert.True(typeof(IStrategyReadContext).IsAssignableFrom(typeof(IBeforeSaveContext)));
        Assert.True(typeof(IStrategyReadContext).IsAssignableFrom(typeof(IBeforeQuitContext)));

        Assert.True(typeof(ISndDeferredActions).IsAssignableFrom(typeof(IStrategyContext)));
        Assert.True(typeof(ISndDeferredActions).IsAssignableFrom(typeof(IBeforeSaveContext)));
        Assert.False(typeof(ISndDeferredActions).IsAssignableFrom(typeof(IBeforeQuitContext)));
    }

    [Fact]
    public void TemplateAccess_HasTemplateAndTryCloneTemplate_WorkBeforeAndAfterLoad()
    {
        var fs = new TestMemoryFileSystem();
        fs.WriteAllText("/res/templates.map", "hero: /res/hero.json", overwrite: true);
        fs.WriteAllText("/res/hero.json", """{"name":"Hero","nodes":{},"strategies":{"lifecycle":[],"active":[],"observer":[]},"data":{}}""", overwrite: true);

        using var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Test", "0.2.0", "Banner"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            SaveRootPath = "/saves",
            InitialSaveRootPath = "/initial",
            EntryConfigPath = "/entry.json",
            AutoDiscoverStrategies = false
        });

        Assert.False(host.Context.Content.Template.HasTemplate("hero"));
        Assert.False(host.Context.Content.Template.TryCloneTemplate("hero", out var missingMeta));
        Assert.Null(missingMeta);

        host.Context.Content.Template.LoadTemplates("/res/templates.map");

        Assert.True(host.Context.Content.Template.HasTemplate("hero"));
        Assert.False(host.Context.Content.Template.HasTemplate("unknown"));

        Assert.True(host.Context.Content.Template.TryCloneTemplate("hero", out var clonedDefault));
        Assert.Equal("Hero", clonedDefault.Name);

        Assert.True(host.Context.Content.Template.TryCloneTemplate("hero", "Hero_2", out var clonedNamed));
        Assert.Equal("Hero_2", clonedNamed.Name);
    }

    [Fact]
    public void SceneHost_FindByDataAndFindByStrategy_ReturnMatchingEntities()
    {
        var world = TestFactory.CreateSndWorld();
        world.RegisterStrategy(() => new TagStrategy());

        var host = new FullMemorySndSceneHost(NullLogger.Instance);
        host.BindWorld(world);
        var stubContext = new StrategyTestContext();
        host.BindContext(NullSndContext.Instance, new SndHookContexts(stubContext, stubContext, stubContext));

        var e1 = host.CreateEntity(new SndMetaFluentBuilder("E1")
            .AddLifecycleStrategy("test.api020.tag")
            .SetString("kind", "tile")
            .Build());
        var e2 = host.CreateEntity(new SndMetaFluentBuilder("E2")
            .SetString("kind", "tile")
            .Build());
        _ = host.CreateEntity(new SndMetaFluentBuilder("E3")
            .SetString("kind", "board")
            .Build());

        var tiles = host.FindByData("kind", "tile");
        Assert.Equal(2, tiles.Count);
        Assert.Contains(e1, tiles);
        Assert.Contains(e2, tiles);

        var tagged = host.FindByStrategy("test.api020.tag");
        Assert.Single(tagged);
        Assert.Same(e1, tagged[0]);

        Assert.Throws<ArgumentException>(() => host.FindByData(" ", "tile"));
        Assert.Throws<ArgumentException>(() => host.FindByStrategy(" "));
    }

    [Fact]
    public void SessionRun_RuntimeServices_StoreRetrieveRemoveAndClearOnDispose()
    {
        var fs = new TestMemoryFileSystem();
        fs.WriteAllText("/entry.json", """{"main_menu_level":"menu","levels":{"menu":{"snd_scene":"/initial/level_menu/snd_scene.json"}}}""", overwrite: true);
        fs.WriteAllText("/initial/level_menu/snd_scene.json", "[]", overwrite: true);
        fs.WriteAllText("/initial/progress.json", """{"activeLevel":"level1","blackboard":{}}""", overwrite: true);
        fs.WriteAllText("/initial/progress_state_machines.json", """{"machines":[]}""", overwrite: true);
        fs.WriteAllText("/initial/level_level1/snd_scene.json", "[]", overwrite: true);
        fs.WriteAllText("/initial/level_level1/session.json", "{}", overwrite: true);
        fs.WriteAllText("/initial/level_level1/state_machines.json", """{"machines":[]}""", overwrite: true);

        using var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Test", "0.2.0", "Banner"),
            FileSystem = fs,
            Logger = NullLogger.Instance,
            SaveRootPath = "/saves",
            InitialSaveRootPath = "/initial",
            EntryConfigPath = "/entry.json",
            AutoDiscoverStrategies = false
        });

        host.Context.Bootstrap();
        host.DriveFrame(0.016);

        var sessionManager = host.Runtime.SessionManager;
        var session = sessionManager.CreateBackgroundSession("bg1", "level1");
        Assert.False(session.TryGetRuntimeService<SampleRuntimeCache>(out _));

        var cache = new SampleRuntimeCache { Hits = 7 };
        session.SetRuntimeService(cache);
        Assert.True(session.TryGetRuntimeService<SampleRuntimeCache>(out var retrieved));
        Assert.Same(cache, retrieved);

        // Runtime services must survive deferred spawns flushed on DriveFrame.
        session.RequestSpawn(new SndMetaFluentBuilder("DeferredSpawnEntity").Build());
        host.DriveFrame(0.016);
        Assert.NotNull(session.FindByName("DeferredSpawnEntity"));
        Assert.True(session.TryGetRuntimeService<SampleRuntimeCache>(out var afterSpawn));
        Assert.Same(cache, afterSpawn);

        Assert.True(session.RemoveRuntimeService<SampleRuntimeCache>());
        Assert.False(session.RemoveRuntimeService<SampleRuntimeCache>());
        Assert.False(session.TryGetRuntimeService<SampleRuntimeCache>(out _));

        session.SetRuntimeService(cache);
        sessionManager.DestroySession("bg1");
        Assert.Throws<ObjectDisposedException>(() =>
        {
            session.TryGetRuntimeService<SampleRuntimeCache>(out _);
        });
    }
}
