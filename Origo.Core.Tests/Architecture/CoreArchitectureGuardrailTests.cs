using Origo.Core.Runtime.Lifecycle;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Runtime;
using Origo.Core.Runtime.Console;
using Origo.Core.Snd;
using Origo.Core.Snd.Entity;
using Origo.Core.Snd.Scene;
using Xunit;
using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Tests;

public class CoreArchitectureGuardrailTests
{
    [Fact]
    public void PrivateFields_FollowUnderscoreCamelCase()
    {
        var violations = PrivateFieldNamingConvention.FindViolations(typeof(OrigoHost).Assembly);
        Assert.Empty(violations);

        var kernelViolations = PrivateFieldNamingConvention.FindViolations(typeof(OrigoRuntime).Assembly);
        Assert.Empty(kernelViolations);

        var contractsViolations = PrivateFieldNamingConvention.FindViolations(typeof(OrigoMeta).Assembly);
        Assert.Empty(contractsViolations);
    }

    [Fact]
    public void TestSupport_PrivateFields_FollowUnderscoreCamelCase()
    {
        var violations = PrivateFieldNamingConvention.FindViolations(typeof(MemoryFileSystem).Assembly);
        Assert.Empty(violations);
    }

    [Fact]
    public void CoreAssembly_ShouldNotContainTestOnlyStubOrLevelBuilder()
    {
        // StubSndSceneHost / StubSndEntity / LevelBuilder are test and offline
        // stub infrastructure. They must live in Origo.TestSupport, not in the
        // production Core assembly (AGENTS.md, early-development rule: framework
        // code is written as if tests do not exist).
        var shellAssembly = typeof(OrigoHost).Assembly;
        var kernelAssembly = typeof(OrigoRuntime).Assembly;
        Assert.Null(shellAssembly.GetType("Origo.Core.Snd.Scene.StubSndSceneHost"));
        Assert.Null(shellAssembly.GetType("Origo.Core.Snd.Scene.StubSndEntity"));
        Assert.Null(shellAssembly.GetType("Origo.Core.Snd.LevelBuilder"));
        Assert.Null(kernelAssembly.GetType("Origo.Core.Snd.Scene.StubSndSceneHost"));
        Assert.Null(kernelAssembly.GetType("Origo.Core.Snd.Scene.StubSndEntity"));
        Assert.Null(kernelAssembly.GetType("Origo.Core.Snd.LevelBuilder"));
    }

    [Fact]
    public void CoreAssembly_ShouldNotReferenceGodot()
    {
        var shellRefs = typeof(OrigoHost).Assembly.GetReferencedAssemblies();
        var kernelRefs = typeof(OrigoRuntime).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(shellRefs,
            r => r.Name != null && r.Name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(kernelRefs,
            r => r.Name != null && r.Name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SceneWriteInterfacesAndSpawnFactory_AreInternal()
    {
        // Low-level scene mutation is framework orchestration only; business
        // code must use ISessionRun.Spawn / RequestKillEntity / state-machine
        // read access. Public interfaces would let any holder of GodotSndManager
        // cast and bypass hook orchestration.
        Assert.False(typeof(ISndSceneHost).IsVisible, "ISndSceneHost must be internal.");
        Assert.False(typeof(ISndSceneAccess).IsVisible, "ISndSceneAccess must be internal.");
        Assert.False(typeof(ISndContextAttachableSceneHost).IsVisible, "ISndContextAttachableSceneHost must be internal.");
        Assert.False(typeof(IOwningSessionBindable).IsVisible, "IOwningSessionBindable must be internal.");
        Assert.False(typeof(SndEntityFactory).IsVisible, "SndEntityFactory must be internal.");
    }

    [Fact]
    public void BootstrapUtilitiesAndMappingLoaders_AreInternal()
    {
        // Strategy auto-discovery, JSON array spawning, and alias/template map
        // loading are orchestrated exclusively by ISndContext.Bootstrap.
        Assert.False(typeof(OrigoAutoInitializer).IsVisible,
            "OrigoAutoInitializer must be internal.");
        Assert.Null(typeof(SndWorld).GetMethod(
            nameof(SndWorld.LoadSceneAliases),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
        Assert.Null(typeof(SndWorld).GetMethod(
            nameof(SndWorld.LoadTemplates),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
    }

    [Fact]
    public void ISndContext_ShouldBeCompositionInterface_WithCompanionProperties()
    {
        var type = typeof(ISndContext);

        var companionProps = new[]
        {
            nameof(ISndContext.State),
            nameof(ISndContext.Runtime),
            nameof(ISndContext.Persistence),
            nameof(ISndContext.Content)
        };

        foreach (var prop in companionProps)
            Assert.NotNull(type.GetProperty(prop));

        var ownMethods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { nameof(ISndContext.Bootstrap), nameof(ISndContext.Shutdown) },
            ownMethods);
    }

    [Fact]
    public void ISndContext_ShouldExposeAllRoleInterfacesAsCompanionProperties()
    {
        var type = typeof(ISndContext);

        Assert.NotNull(type.GetProperty(nameof(ISndContext.State)));
        Assert.NotNull(type.GetProperty(nameof(ISndContext.Runtime)));
        Assert.NotNull(type.GetProperty(nameof(ISndContext.Content)));
        Assert.NotNull(typeof(ISndContextContent).GetProperty(nameof(ISndContextContent.Template)));
        Assert.NotNull(typeof(ISndContextContent).GetProperty(nameof(ISndContextContent.FileAccess)));
        Assert.NotNull(typeof(ISndContextContent).GetProperty(nameof(ISndContextContent.EntryConfigPath)));
        Assert.NotNull(typeof(ISndContextRuntime).GetProperty(nameof(ISndContextRuntime.Deferred)));
        Assert.NotNull(typeof(ISndContextRuntime).GetProperty(nameof(ISndContextRuntime.ConsoleAccess)));
        Assert.NotNull(typeof(ISndContextState).GetProperty(nameof(ISndContextState.Blackboard)));
        Assert.NotNull(typeof(ISndContextState).GetProperty(nameof(ISndContextState.StateMachines)));
        Assert.NotNull(typeof(ISndContextState).GetProperty(nameof(ISndContextState.StateMachineContext)));
        Assert.NotNull(type.GetProperty(nameof(ISndContext.Persistence)));
        Assert.NotNull(typeof(ISndContextPersistence).GetProperty(nameof(ISndContextPersistence.Save)));
        Assert.NotNull(typeof(ISndContextPersistence).GetProperty(nameof(ISndContextPersistence.Lifecycle)));
        Assert.NotNull(typeof(ISndContextPersistence).GetProperty(nameof(ISndContextPersistence.ArchiveFileAccess)));
        Assert.NotNull(typeof(ISndContextPersistence).GetProperty(nameof(ISndContextPersistence.SaveRootPath)));
        Assert.NotNull(typeof(ISndContextPersistence).GetProperty(nameof(ISndContextPersistence.InitialSaveRootPath)));

        var interfaces = type.GetInterfaces();
        Assert.DoesNotContain(typeof(ISndBlackboardAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndDeferredActions), interfaces);
        Assert.DoesNotContain(typeof(ISndTemplateAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndConsoleAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndStateMachineAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndSaveOperations), interfaces);
        Assert.DoesNotContain(typeof(ISndLifecycleOperations), interfaces);
        Assert.DoesNotContain(typeof(ISndFileAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndArchiveFileAccess), interfaces);
        Assert.DoesNotContain(typeof(IStateMachineContext), interfaces);
    }

    [Fact]
    public void IStateMachineContext_ShouldInheritSharedRoleInterfaces()
    {
        var type = typeof(IStateMachineContext);
        var interfaces = type.GetInterfaces();

        Assert.Contains(typeof(ISndBlackboardAccess), interfaces);
        Assert.Contains(typeof(ISndDeferredActions), interfaces);

        var ownMethods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Assert.DoesNotContain(ownMethods, m => m.Name == "get_SystemBlackboard");
        Assert.DoesNotContain(ownMethods, m => m.Name == "get_ProgressBlackboard");
        Assert.DoesNotContain(ownMethods, m => m.Name == "EnqueueBusinessDeferred");
    }

    [Fact]
    public void ConsolePump_ShouldNotBePublicBusinessSurface()
    {
        // Console processing belongs to the fixed frame order driven by
        // IOrigoFrameDriver.DriveFrame. Neither the business-facing console
        // companion nor the concrete OrigoConsole type may expose a direct
        // pump that can execute commands outside that order.
        var companionMethods = typeof(ISndConsoleAccess)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Select(m => m.Name);
        Assert.DoesNotContain("ProcessConsolePending", companionMethods);
        Assert.Null(typeof(OrigoConsole).GetMethod(
            "ProcessPending", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
        Assert.NotNull(typeof(OrigoConsole).GetMethod(
            "ProcessPending", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
    }

    [Fact]
    public void SessionFrameSteps_ShouldNotBePublicBusinessSurface()
    {
        // Session frame steps are kernel orchestration driven by
        // IOrigoFrameDriver.DriveFrame; the public session contract keeps
        // lifecycle operations only.
        var methods = typeof(ISessionManager)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .ToArray();
        Assert.DoesNotContain("ProcessAllSessions", methods);
        Assert.DoesNotContain("KillPendingAllSessions", methods);
        Assert.False(typeof(ISessionManagerFrameDriver).IsVisible);
    }

    [Fact]
    public void DeferredFlush_ShouldNotBePublicBusinessSurface()
    {
        // Frame flushing is owned by IOrigoFrameDriver.DriveFrame. A public
        // flush on ISndDeferredActions or OrigoRuntime would let business code
        // run the business queue -> kill sweep -> system queue outside the
        // entity-processing/console frame order.
        var deferredMethods = typeof(ISndDeferredActions)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Select(m => m.Name);
        Assert.DoesNotContain("FlushDeferredActionsForCurrentFrame", deferredMethods);
        Assert.Null(typeof(OrigoRuntime).GetMethod(
            nameof(OrigoRuntime.FlushEndOfFrameDeferred),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
    }

    // ── Behavioral replacements for reflection-based implementation-detail tests ──

    [Fact]
    public void Consumer_UsingOnlyPublicInterfaces_CanPerformSaveLoadWorkflow()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var runtime = TestFactory.CreateRuntime(logger, host);
        var fs = new TestMemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "res://initial", "entry.json"));

        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var fg = (SessionRun?)ctx.Runtime.SessionManager.ForegroundSession;
        Assert.NotNull(fg);
        fg.SessionBlackboard.SetValue("test_key", "test_value");

        ctx.Save.RequestSaveGame("slot_01");
        ctx.FlushFrame();

        Assert.True(fs.Exists("root/save_slot_01/progress.json"));
    }

    [Fact]
    public void Consumer_AccessesAllRoleInterfaces_ThroughISndContext()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var fs = new TestMemoryFileSystem();
        var runtime = TestFactory.CreateRuntime(logger, host, new TypeStringMapping(),
            new Blackboard.Blackboard(), fs);
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "res://initial", "entry.json"));

        var bb = ((ISndContext)ctx).State.Blackboard;
        bb.SystemBlackboard.SetValue("consumer_key", "consumer_value");
        var (found, val) = bb.SystemBlackboard.TryGet<string>("consumer_key");
        Assert.True(found);
        Assert.Equal("consumer_value", val);

        var def = ((ISndContext)ctx).Runtime.Deferred;
        var executed = false;
        def.EnqueueBusinessDeferred(() => executed = true);
        ctx.FlushFrame();
        Assert.True(executed);

        var save = ((ISndContext)ctx).Persistence.Save;
        Assert.Empty(save.ListSaves());

        var lifecycle = ((ISndContext)ctx).Persistence.Lifecycle;
        Assert.False(lifecycle.HasContinueData());

        Assert.NotNull(ctx.Runtime.SessionManager);

        var console = ((ISndContext)ctx).Runtime.ConsoleAccess;
        Assert.False(console.TrySubmitConsoleCommand(""));

        ctx.FlushFrame();
        ctx.FlushFrame();

        ISndFileAccess fileAccess = ((ISndContext)ctx).Content.FileAccess;
        Assert.False(fileAccess.FileExists("nonexistent.json"));
        var writeNode = DataSourceNode.CreateObject();
        writeNode.Add("test_key", DataSourceNode.CreateString("hello"));
        fileAccess.WriteFile("test.json", writeNode);
        Assert.True(fileAccess.FileExists("test.json"));
        var readNode = fileAccess.ReadFile("test.json");
        Assert.Equal("hello", readNode["test_key"].AsString());

        ISndArchiveFileAccess archiveFileAccess = ((ISndContext)ctx).Persistence.ArchiveFileAccess;
        Assert.False(archiveFileAccess.FileExists("nonexistent.json"));
        var archiveNode = DataSourceNode.CreateObject();
        archiveNode.Add("archive_key", DataSourceNode.CreateString("world"));
        archiveFileAccess.WriteFile("archive_test.json", archiveNode);
        Assert.True(archiveFileAccess.FileExists("archive_test.json"));
        var archiveReadNode = archiveFileAccess.ReadFile("archive_test.json");
        Assert.Equal("world", archiveReadNode["archive_key"].AsString());
    }

    [Fact]
    public void SessionLifecycle_ManagedThroughISessionManager()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var runtime = TestFactory.CreateRuntime(logger, host);
        var fs = new TestMemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "res://initial", "entry.json"));

        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var bg = (SessionRun)ctx.Runtime.SessionManager.CreateBackgroundSession("bg1", "bg1_level");
        bg.SessionBlackboard.SetValue("bg_key", "bg_value");

        Assert.True(ctx.Runtime.SessionManager.Contains("bg1"));
        Assert.NotNull(ctx.Runtime.SessionManager.TryGet("bg1"));
        Assert.Contains("bg1", ctx.Runtime.SessionManager.Keys);

        ctx.Runtime.SessionManager.DestroySession("bg1");
        Assert.False(ctx.Runtime.SessionManager.Contains("bg1"));
    }

    [Fact]
    public void SaveLoad_TriggeredThroughISndSaveOperations()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var runtime = TestFactory.CreateRuntime(logger, host);
        var fs = new TestMemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "res://initial", "entry.json"));

        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        ctx.Blackboard.ProgressBlackboard!.SetValue("score", 99);
        ctx.Runtime.SessionManager.ForegroundSession!.SessionBlackboard.SetValue("level_data", "xyz");

        ctx.Save.RequestSaveGameAuto();
        ctx.FlushFrame();

        var saveOps = ctx.Save;
        var saves = saveOps.ListSaves();
        Assert.NotEmpty(saves);

        var lifecycleOps = ctx.Lifecycle;
        Assert.True(lifecycleOps.HasContinueData());
    }

    [Fact]
    public void ISessionRun_ProvidesRuntimeAccess()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var runtime = TestFactory.CreateRuntime(logger, host);
        var fs = new TestMemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "res://initial", "entry.json"));

        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var bg = (SessionRun)ctx.Runtime.SessionManager.CreateBackgroundSession("bg1", "bg1_level");

        bg.SessionBlackboard.SetValue("item", "sword");
        var (found, value) = bg.SessionBlackboard.TryGet<string>("item");
        Assert.True(found);
        Assert.Equal("sword", value);

        Assert.Equal("bg1_level", bg.LevelId);
        Assert.False(bg.IsFrontSession);
        Assert.NotNull(bg.GetSessionStateMachines());

        bg.Dispose();
    }

    [Fact]
    public void SessionManager_ProvidesCreateAndDestroyOperations()
    {
        var logger = new TestLogger();
        var host = new TestSndSceneHost();
        var runtime = TestFactory.CreateRuntime(logger, host);
        var fs = new TestMemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "res://initial", "entry.json"));

        fs.SeedFile("entry.json", "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }");
        fs.SeedFile("res://levels/main_menu.json", "[]"); ;
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession);
        Assert.NotEmpty(ctx.Runtime.SessionManager.Keys);

        var bg = (SessionRun)ctx.Runtime.SessionManager.CreateBackgroundSession("side", "side_level", true);
        Assert.True(ctx.Runtime.SessionManager.Contains("side"));

        ctx.Runtime.SessionManager.DestroySession("side");
        Assert.False(ctx.Runtime.SessionManager.Contains("side"));

        ((IOrigoFrameDriver)ctx.Runtime).DriveFrame(0.016);

        bg.Dispose();
    }

    [Fact]
    public void ConsoleCommandHandlerBase_ShouldBePublic_SoExternalProjectsCanExtendIt()
    {
        var type = typeof(Origo.Core.Runtime.Console.ConsoleCommandHandlerBase);
        Assert.True(type.IsPublic || type.IsNestedPublic,
            "ConsoleCommandHandlerBase must be public so external projects " +
            "(such as origo.demo) can derive custom console command handlers.");
    }

    [Fact]
    public void SndContext_ShouldNotImplementRoleInterfaces()
    {
        var type = typeof(SndContext);
        var interfaces = type.GetInterfaces();

        Assert.DoesNotContain(typeof(ISndBlackboardAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndDeferredActions), interfaces);
        Assert.DoesNotContain(typeof(ISndTemplateAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndConsoleAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndStateMachineAccess), interfaces);
        Assert.DoesNotContain(typeof(ISndSaveOperations), interfaces);
        Assert.DoesNotContain(typeof(ISndLifecycleOperations), interfaces);
        Assert.DoesNotContain(typeof(IStateMachineContext), interfaces);

        Assert.Contains(typeof(ISndContext), interfaces);
    }

    [Fact]
    public void SndContext_CompanionProperties_ShareConsistentState()
    {
        var runtime = TestFactory.CreateRuntime(new TestLogger(), new TestSndSceneHost());
        var fs = new TestMemoryFileSystem();
        var dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var ctx = new SndContext(new SndContextParameters(runtime, dataSourceIo, metaAccess, pathResolver, "root", "initial", "entry.json"));

        Assert.Same(((ISndContext)ctx).State.Blackboard.SystemBlackboard, ((ISndContext)ctx).State.StateMachineContext.SystemBlackboard);
        Assert.Same(((ISndContext)ctx).State.Blackboard.ProgressBlackboard, ((ISndContext)ctx).State.StateMachineContext.ProgressBlackboard);

        var executed = false;
        ((ISndContext)ctx).Runtime.Deferred.EnqueueBusinessDeferred(() => executed = true);
        ctx.FlushFrame();
        Assert.True(executed);
    }

    [Fact]
    public void SndEntity_LifecycleMethods_ShouldBeInternal()
    {
        var type = typeof(SndEntity);
        var lifecycleMethods = new[]
        {
            nameof(SndEntity.Process)
        };

        foreach (var methodName in lifecycleMethods)
        {
            var method = type.GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.NotNull(method);
            Assert.False(method!.IsPublic,
                $"SndEntity.{methodName} must be internal: lifecycle orchestration is driven " +
                "by ISessionRun / SndEntityFactory, not through concrete-type casts.");
        }
    }

    [Fact]
    public void IEntityLifecycle_ShouldBeInternal()
    {
        var type = typeof(IEntityLifecycle);
        Assert.True(type.IsNotPublic,
            "IEntityLifecycle must be internal: business code must not trigger lifecycle " +
            "hooks directly; framework and adapter projects reach it via InternalsVisibleTo.");
    }
}

public class CoreShellApiClassificationGuardTests
{
    [Fact]
    public void ShellApiClassification_CoversEveryCoreExport()
    {
        var violations = ShellApiClassificationInventory.FindViolations(typeof(OrigoHost).Assembly);
        Assert.Empty(violations);
    }
}

public class CoreContractsShellApiClassificationGuardTests
{
    [Fact]
    public void ShellApiClassification_CoversEveryContractsExport()
    {
        var violations = ShellApiClassificationInventory.FindViolations(typeof(Origo.Core.OrigoMeta).Assembly);
        Assert.Empty(violations);
    }

    [Fact]
    public void Contracts_ShouldNotReferenceImplementationsOrGodot()
    {
        var references = typeof(Origo.Core.OrigoMeta).Assembly.GetReferencedAssemblies();
        var implementationReferences = references
            .Where(reference => reference.Name is not null)
            .Select(reference => reference.Name!)
            .ToArray();

        Assert.DoesNotContain(implementationReferences, name =>
            string.Equals(name, "Origo.Core", StringComparison.Ordinal)
            || string.Equals(name, "Origo.GodotAdapter", StringComparison.Ordinal)
            || string.Equals(name, "Origo.ConsoleBridge", StringComparison.Ordinal));
        Assert.DoesNotContain(implementationReferences, name =>
            name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Core_ShouldReferenceContracts()
    {
        var references = typeof(OrigoHost).Assembly.GetReferencedAssemblies();
        Assert.Contains(references, reference =>
            string.Equals(reference.Name, "Origo.Core.Contracts", StringComparison.Ordinal));
    }
}

public class CoreKernelShellApiClassificationGuardTests
{
    [Fact]
    public void ShellApiClassification_CoversEveryKernelExport()
    {
        var violations = ShellApiClassificationInventory.FindViolations(
            typeof(Origo.Core.Addons.FastNoiseLite.FastNoiseLite).Assembly);
        Assert.Empty(violations);
    }

    [Fact]
    public void Kernel_ShouldNotReferenceImplementationsOrGodot()
    {
        var references = typeof(Origo.Core.Addons.FastNoiseLite.FastNoiseLite).Assembly
            .GetReferencedAssemblies();
        var names = references
            .Where(reference => reference.Name is not null)
            .Select(reference => reference.Name!)
            .ToArray();

        Assert.DoesNotContain(names, name =>
            string.Equals(name, "Origo.Core", StringComparison.Ordinal)
            || string.Equals(name, "Origo.GodotAdapter", StringComparison.Ordinal)
            || string.Equals(name, "Origo.ConsoleBridge", StringComparison.Ordinal));
        Assert.DoesNotContain(names, name =>
            name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Kernel_ShouldReferenceContracts()
    {
        var references = typeof(Origo.Core.Addons.FastNoiseLite.FastNoiseLite).Assembly
            .GetReferencedAssemblies();
        Assert.Contains(references, reference =>
            string.Equals(reference.Name, "Origo.Core.Contracts", StringComparison.Ordinal));
    }

    [Fact]
    public void Core_ShouldReferenceKernel()
    {
        var references = typeof(OrigoHost).Assembly.GetReferencedAssemblies();
        Assert.Contains(references, reference =>
            string.Equals(reference.Name, "Origo.Core.Kernel", StringComparison.Ordinal));
    }
}

public class HostContractsIdentityTests
{
    [Fact]
    public void OrigoRuntimeAndSndWorld_ShouldLiveInKernelAssembly()
    {
        Assert.Equal("Origo.Core.Kernel",
            typeof(Origo.Core.Runtime.OrigoRuntime).Assembly.GetName().Name);
        Assert.Equal("Origo.Core.Kernel",
            typeof(Origo.Core.Snd.SndWorld).Assembly.GetName().Name);
        Assert.Equal("Origo.Core.Kernel",
            typeof(Origo.Core.Snd.SndContext).Assembly.GetName().Name);
        Assert.Equal("Origo.Core.Kernel",
            typeof(Origo.Core.Snd.SndContextParameters).Assembly.GetName().Name);
    }

    [Fact]
    public void RuntimeContracts_ShouldLiveInContractsAssembly()
    {
        Assert.Equal("Origo.Core.Contracts",
            typeof(Origo.Core.Abstractions.Runtime.IOrigoRuntime).Assembly.GetName().Name);
        Assert.Equal("Origo.Core.Contracts",
            typeof(Origo.Core.Abstractions.Runtime.ISndWorldAccess).Assembly.GetName().Name);
        Assert.Equal("Origo.Core.Contracts",
            typeof(OrigoHostOptions).Assembly.GetName().Name);
    }
}

public class DataSourceContractsIdentityTests
{
    [Fact]
    public void DataSourceNode_ShouldLiveInContractsAssembly()
    {
        Assert.Equal("Origo.Core.Contracts",
            typeof(Origo.Core.DataSource.DataSourceNode).Assembly.GetName().Name);
    }
}

public class TypedDataHomeIdentityTests
{
    [Fact]
    public void TypedData_ShouldLiveInContractsAssembly()
    {
        Assert.Equal("Origo.Core.Contracts",
            typeof(Origo.Core.Snd.Metadata.TypedData).Assembly.GetName().Name);
    }

    [Fact]
    public void CoreAssembly_ShouldNotDeclareTypedData()
    {
        Assert.Null(typeof(OrigoHost).Assembly.GetType("Origo.Core.Snd.Metadata.TypedData"));
        Assert.Null(typeof(OrigoRuntime).Assembly.GetType("Origo.Core.Snd.Metadata.TypedData"));
    }
}

public class SndContractsIdentityTests
{
    [Fact]
    public void SndEntityContract_ShouldLiveInContractsAssembly()
    {
        Assert.Equal("Origo.Core.Contracts",
            typeof(Origo.Core.Abstractions.Entity.ISndEntity).Assembly.GetName().Name);
    }

    [Fact]
    public void SndContextContract_ShouldLiveInContractsAssembly()
    {
        Assert.Equal("Origo.Core.Contracts",
            typeof(Origo.Core.Snd.ISndContext).Assembly.GetName().Name);
    }

    [Fact]
    public void StrategyHookContexts_ShouldExposeOnlyPhaseCapabilities()
    {
        // The exact declared member set pins the capability model: host
        // orchestration (Bootstrap, Shutdown, save/load/switch/delete/continue,
        // console submission, static writes) must never be added without
        // failing this guard.
        Assert.Equal(["ArchiveFiles", "Content", "Logger"], DeclaredMemberNames(typeof(IStrategyReadContext)));
        Assert.Equal(["ProgressStateMachines"], DeclaredMemberNames(typeof(IStrategyContext)));
        Assert.Equal(["ArchiveFiles"], DeclaredMemberNames(typeof(IBeforeSaveContext)));
        Assert.Empty(DeclaredMemberNames(typeof(IBeforeQuitContext)));

        Assert.Equal(
            [typeof(ISndBlackboardAccess)],
            InheritedInterfaces(typeof(IStrategyReadContext)));
        Assert.Equal(
            [typeof(ISndBlackboardAccess), typeof(ISndDeferredActions), typeof(IStrategyReadContext)],
            InheritedInterfaces(typeof(IStrategyContext)));
        Assert.Equal(
            [typeof(ISndBlackboardAccess), typeof(ISndDeferredActions), typeof(IStrategyReadContext)],
            InheritedInterfaces(typeof(IBeforeSaveContext)));
        Assert.Equal(
            [typeof(ISndBlackboardAccess), typeof(IStrategyReadContext)],
            InheritedInterfaces(typeof(IBeforeQuitContext)));

        Assert.Equal(
            typeof(IStrategyArchiveReadAccess),
            typeof(IStrategyReadContext).GetProperty(nameof(IStrategyReadContext.ArchiveFiles))!.PropertyType);
        Assert.Equal(
            typeof(IStrategyArchiveWriteAccess),
            typeof(IBeforeSaveContext).GetProperty(nameof(IBeforeSaveContext.ArchiveFiles))!.PropertyType);
        Assert.True(
            typeof(IStrategyArchiveReadAccess).IsAssignableFrom(typeof(IStrategyArchiveWriteAccess)),
            "The BeforeSave archive view must remain a read-only archive view.");

        // Concrete internal views must implement only their phase interface and
        // the shared role interfaces; a view that implements ISndContext would
        // reopen the host facade through a downcast.
        AssertViewInterfaces(typeof(SndStrategyContext), typeof(IStrategyContext), hasDeferredActions: true);
        AssertViewInterfaces(typeof(SndBeforeSaveContext), typeof(IBeforeSaveContext), hasDeferredActions: true);
        AssertViewInterfaces(typeof(SndBeforeQuitContext), typeof(IBeforeQuitContext), hasDeferredActions: false);

        // The nested projections/proxies returned by the view properties are
        // part of the same boundary: each must expose exactly its declared
        // capability interface, so a host accessor cannot be added without
        // failing this guard.
        Assert.Equal([typeof(IStrategyArchiveReadAccess)],
            InheritedInterfaces(typeof(SndArchiveReadAccess)));
        Assert.Equal([typeof(IStrategyContentReadAccess)],
            InheritedInterfaces(typeof(SndContentReadAccess)));
        Assert.Equal(
            [typeof(IStrategyArchiveReadAccess), typeof(IStrategyArchiveWriteAccess)],
            InheritedInterfaces(typeof(SndBeforeSaveArchiveAccess)));
        Assert.Equal([typeof(IStateMachineContainer)],
            InheritedInterfaces(typeof(SndPhaseCheckedStateMachineAccess)));
        Assert.Equal([typeof(IStateMachine)],
            InheritedInterfaces(typeof(SndStateMachineAccess)));
    }

    private static void AssertViewInterfaces(Type implementation, Type viewInterface, bool hasDeferredActions)
    {
        var expectedList = new List<Type>
        {
            typeof(ISndBlackboardAccess),
            typeof(IStrategyReadContext),
            viewInterface
        };
        if (hasDeferredActions)
            expectedList.Add(typeof(ISndDeferredActions));
        var expected = expectedList.OrderBy(candidate => candidate.Name, StringComparer.Ordinal);
        Assert.Equal(expected, InheritedInterfaces(implementation));
        Assert.DoesNotContain(typeof(ISndContext), implementation.GetInterfaces());
    }

    private static IEnumerable<string> DeclaredMemberNames(Type type) =>
        type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(member => member is not MethodInfo { IsSpecialName: true })
            .Select(member => member.Name)
            .OrderBy(name => name, StringComparer.Ordinal);

    private static IEnumerable<Type> InheritedInterfaces(Type type) =>
        type.GetInterfaces().OrderBy(candidate => candidate.Name, StringComparer.Ordinal);
}

public class ShellRuntimeSurfaceConvergenceTests
{
    [Fact]
    public void ShellRuntimeSurfaces_ShouldExposeSingleBlackboardAndMetaListPaths()
    {
        Assert.Null(typeof(IOrigoRuntime).GetProperty("SystemBlackboard"));
        Assert.Null(typeof(ISndWorldAccess).GetMethod("ResolveMetaListFromJsonArray"));
        Assert.NotNull(typeof(ISndContext).GetProperty("State"));
        Assert.NotNull(typeof(ISndContextState).GetProperty("Blackboard"));
        Assert.NotNull(typeof(ISndTemplateAccess).GetMethod("ResolveMetaListFromJsonArray"));
    }
}
