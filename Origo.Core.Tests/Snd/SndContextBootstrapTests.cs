using System;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Snd;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;
using System.IO;

namespace Origo.Core.Tests;

public class SndContextBootstrapTests
{
    [Fact]
    public void Bootstrap_CompletesWithoutError()
    {
        var ctx = CreateBootstrapContext(out var fs);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        var ex = Record.Exception(() => ctx.Bootstrap());
        Assert.Null(ex);
    }

    [Fact]
    public void Bootstrap_AfterCall_ForegroundSessionIsEstablished()
    {
        var ctx = CreateBootstrapContext(out var fs);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        ctx.Bootstrap();
        ctx.FlushFrame();

        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession);
    }

    [Fact]
    public void Bootstrap_CompletionState_TransitionsAfterEntryLoad()
    {
        var ctx = CreateBootstrapContext(out var fs);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        ctx.Bootstrap();

        Assert.False(ctx.Lifecycle.IsBootstrapCompleted);
        Assert.False(ctx.RuntimeFacet.IsPersistenceIdle);
        Assert.Equal(1, ctx.RuntimeFacet.GetPendingPersistenceRequestCount());

        ctx.FlushFrame();

        Assert.True(ctx.Lifecycle.IsBootstrapCompleted);
        Assert.True(ctx.RuntimeFacet.IsPersistenceIdle);
        Assert.Equal(0, ctx.RuntimeFacet.GetPendingPersistenceRequestCount());
    }

    [Fact]
    public void Bootstrap_EntryLoadFailure_LeavesCompletionFalseAndPersistenceIdle()
    {
        var ctx = CreateBootstrapContext(out _);
        ctx.Bootstrap();

        Assert.Throws<FileNotFoundException>(() => ctx.FlushFrame());

        Assert.False(ctx.Lifecycle.IsBootstrapCompleted);
        Assert.True(ctx.RuntimeFacet.IsPersistenceIdle);
        Assert.Equal(0, ctx.RuntimeFacet.GetPendingPersistenceRequestCount());
    }

    [Fact]
    public void Bootstrap_WithConfigureConverters_CallbackIsInvoked()
    {
        var invoked = false;
        var ctx = CreateBootstrapContext(out var fs,
            configureConverters: _ => invoked = true);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        ctx.Bootstrap();

        Assert.True(invoked);
    }

    [Fact]
    public void Bootstrap_AutoDiscoverDisabled_SkipsStrategyDiscovery()
    {
        var ctx = CreateBootstrapContext(out var fs, autoDiscover: false);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        ctx.Bootstrap();

        var registered = ctx.Runtime.SndWorld.GetRegisteredStrategyIndices();
        Assert.Empty(registered);
    }

    [Fact]
    public void Bootstrap_InvalidStrategyOrdering_ThrowsDuringSeal()
    {
        var ctx = CreateBootstrapContext(out _);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new BootstrapMissingTarget());
        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
        Assert.Contains("order.bootstrap_missing", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Bootstrap_WithTemplates_LoadsAndAllowsCloning()
    {
        var ctx = CreateBootstrapContext(out var fs, templateMapPath: "maps/templates.map");
        fs.SeedFile("maps/templates.map", "hero: templates/hero.json");
        fs.SeedFile("templates/hero.json",
            """
            {
                "name": "HeroTemplate",
                "node": { "pairs": {} },
                "strategy": { "lifecycle_indices": [] },
                "data": { "pairs": {} }
            }
            """);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        ctx.Bootstrap();
        ctx.FlushFrame();

        var clone = ctx.Template.CloneTemplate("hero", "MyHero");
        Assert.Equal("MyHero", clone.Name);
    }

    [Fact]
    public void Bootstrap_WithoutEntryJson_ThrowsOnFlush()
    {
        var ctx = CreateBootstrapContext(out _);

        ctx.Bootstrap();

        Assert.Throws<FileNotFoundException>(() => ctx.FlushFrame());
    }

    [Fact]
    public void SaveRootPath_ReturnsConstructorValue()
    {
        var ctx = CreateBootstrapContext(out _);
        Assert.Equal("root", ctx.SaveRootPath);
    }

    [Fact]
    public void InitialSaveRootPath_ReturnsConstructorValue()
    {
        var ctx = CreateBootstrapContext(out _);
        Assert.Equal("res://initial", ctx.InitialSaveRootPath);
    }

    [Fact]
    public void EntryConfigPath_ReturnsConstructorValue()
    {
        var ctx = CreateBootstrapContext(out _);
        Assert.Equal("entry.json", ctx.EntryConfigPath);
    }

    [Fact]
    public void Bootstrap_Twice_Throws()
    {
        var ctx = CreateBootstrapContext(out var fs);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        ctx.Bootstrap();

        Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
    }

    [Fact]
    public void Bootstrap_WhenSceneHostTopologyUnbound_Throws()
    {
        var logger = new TestLogger();
        var fs = new MemoryFileSystem();
        var tm = new TypeStringMapping();
        var host = new FullMemorySndSceneHost(logger);
        host.BindWorld(TestFactory.CreateSndWorld(tm, logger, fs));
        var runtime = TestFactory.CreateRuntime(logger, host, tm, new Blackboard.Blackboard(), fs);
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "res://initial", "entry.json"));
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        var ex = Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
        Assert.Contains("not bound to a context", ex.Message);
    }

    [Fact]
    public void Bootstrap_AfterUnboundHostFailure_CannotBeRetried()
    {
        var logger = new TestLogger();
        var fs = new MemoryFileSystem();
        var tm = new TypeStringMapping();
        var host = new FullMemorySndSceneHost(logger);
        host.BindWorld(TestFactory.CreateSndWorld(tm, logger, fs));
        var runtime = TestFactory.CreateRuntime(logger, host, tm, new Blackboard.Blackboard(), fs);
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "res://initial", "entry.json"));
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;

        Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());

        // The single-use guard is committed before bootstrap work starts, so
        // even a failed first attempt leaves the context non-retryable.
        host.BindContext(ctx);
        var retry = Assert.Throws<InvalidOperationException>(() => ctx.Bootstrap());
        Assert.Contains("already been executed", retry.Message);
    }

    // ── IStateMachineContext after Bootstrap ──────────────────────────

    [Fact]
    public void IStateMachineContext_SceneAccess_AfterBootstrap_NotNull()
    {
        var ctx = CreateBootstrapContext(out var fs);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Bootstrap();
        ctx.FlushFrame();

        var smCtx = ctx.StateMachineContext;
        Assert.NotNull(smCtx.SceneAccess);
    }

    [Fact]
    public void IStateMachineContext_SystemBlackboard_AfterBootstrap_NotNull()
    {
        var ctx = CreateBootstrapContext(out var fs);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Bootstrap();
        ctx.FlushFrame();

        var smCtx = ctx.StateMachineContext;
        Assert.NotNull(smCtx.SystemBlackboard);
    }

    [Fact]
    public void IStateMachineContext_ProgressBlackboard_AfterBootstrap_NotNull()
    {
        var ctx = CreateBootstrapContext(out var fs);
        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Bootstrap();
        ctx.FlushFrame();

        var smCtx = ctx.StateMachineContext;
        Assert.NotNull(smCtx.ProgressBlackboard);
    }

    // ── CloneTemplate edge cases ───────────────────────────────────────

    [Fact]
    public void CloneTemplate_NullKey_ThrowsArgumentException()
    {
        var ctx = CreateBootstrapContext(out _);
        Assert.Throws<ArgumentException>(() => ctx.Template.CloneTemplate(null!));
    }

    [Fact]
    public void CloneTemplate_WhitespaceKey_ThrowsArgumentException()
    {
        var ctx = CreateBootstrapContext(out _);
        Assert.Throws<ArgumentException>(() => ctx.Template.CloneTemplate("   "));
    }

    [Fact]
    public void CloneTemplate_NonExistingKey_Throws()
    {
        var ctx = CreateBootstrapContext(out _);
        Assert.Throws<InvalidOperationException>(() => ctx.Template.CloneTemplate("does_not_exist"));
    }

    [StrategyIndex("order.bootstrap_a", Before = new[] { "order.bootstrap_missing" })]
    private sealed class BootstrapMissingTarget : LifecycleStrategyBase { }

    // ── Helpers ────────────────────────────────────────────────────────

    private static SndContext CreateBootstrapContext(
        out MemoryFileSystem fs,
        bool autoDiscover = false,
        string? templateMapPath = null,
        Action<DataSourceConverterRegistry>? configureConverters = null,
        string[]? skipPrefixes = null)
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var tm = new TypeStringMapping();
        var bb = new Blackboard.Blackboard();
        fs = new MemoryFileSystem();
        var io = TestFactory.CreateIoGateway(fs);
        var metaAccess = TestFactory.CreateFileMetaAccess(fs);
        var pathResolver = TestFactory.CreatePathResolver(fs);
        var runtime = TestFactory.CreateRuntime(logger, host, tm, bb, fs);
        return new SndContext(new SndContextParameters(runtime, io, metaAccess, pathResolver, "root", "res://initial", "entry.json")
        {
            AutoDiscoverStrategies = autoDiscover,
            DiscoverySkipPrefixes = skipPrefixes,
            SndTemplateMapPath = templateMapPath,
            ConfigureConverters = configureConverters
        });
    }
}
