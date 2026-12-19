using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Origo.Core;
using Origo.Core.Abstractions.Console;
using Origo.TestSupport;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Kernel.Ports;
using Origo.Core.Runtime.Console;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public class OrigoHostTests
{
    [Fact]
    public void HostKernelPort_ShouldBeInternal_AndLiveInKernelPortsNamespace()
    {
        var portType = typeof(HostKernelPort);
        Assert.False(portType.IsVisible, "Kernel ports must remain internal.");
        Assert.Equal("Origo.Core.Kernel.Ports", portType.Namespace);
        Assert.DoesNotContain(portType.Assembly.GetExportedTypes(), type => type == portType);
    }

    [Fact]
    public void HostConstruction_WithoutPersistence_UsesInMemorySystemBlackboard()
    {
        var options = new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            AutoDiscoverStrategies = false,
        };
        var services = HostConstruction.CreateServices(options, HostUnavailableFileSystem.Instance);

        var blackboard = HostConstruction.CreateSystemBlackboard(null, services, null);

        Assert.IsType<Origo.Core.Blackboard.Blackboard>(blackboard);
    }

    [Fact]
    public void OrigoHost_ShouldCreateStableRuntimeAndRunBackgroundWorkflow()
    {
        var fileSystem = new MemoryFileSystem();
        fileSystem.WriteAllText("entry.json",
            "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }",
            overwrite: true);
        fileSystem.WriteAllText("main_menu.json", "[]", overwrite: true);

        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            FileSystem = fileSystem,
            AutoDiscoverStrategies = false,
        });

        Assert.IsType<IOrigoRuntime>(host.Runtime, exactMatch: false);
        Assert.IsType<ISndWorldAccess>(host.Runtime.SndWorld, exactMatch: false);
        Assert.NotNull(host.Context);

        host.Runtime.SndWorld.RegisterStrategy(static () => new HostProbeStrategy());
        host.Bootstrap();
        host.DriveFrame(0.016);

        var session = host.Runtime.SessionManager.ForegroundSession;
        Assert.NotNull(session);
        var entity = session.Spawn(new SndMetaFluentBuilder("HostProbe")
            .AddLifecycleStrategy(HostProbeStrategy.Index)
            .Build());

        host.DriveFrame(0.016);

        var (found, ticks) = entity.TryGetData<int>("host_probe_ticks");
        Assert.True(found);
        Assert.True(ticks >= 2);
    }

    [Fact]
    public void OrigoHost_Dispose_IsIdempotentAndRejectsLaterBootstrap()
    {
        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            AutoDiscoverStrategies = false,
        });

        // Consumers may own the host through `using`; the existing Dispose()
        // implementation is the interface implementation and keeps its
        // idempotent/retryable semantics.
        // Compile-time proof that the host facade implements IDisposable.
        IDisposable disposable = host;
        Assert.Same(host, disposable);

        host.Dispose();
        host.Dispose();

        Assert.Throws<InvalidOperationException>(() => host.Bootstrap());
    }

    [Fact]
    public void OrigoHost_UsingScope_DisposesAndRemainsIdempotent()
    {
        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            AutoDiscoverStrategies = false,
        });

        using (host)
        {
            Assert.NotNull(host.Runtime);
            Assert.NotNull(host.Context);
        }

        // The using scope alone must have shut the host down: bootstrap is
        // rejected and a second shutdown remains idempotent. No manual Dispose
        // happens here, so this proves scope disposal rather than the explicit
        // Dispose path.
        Assert.Throws<InvalidOperationException>(() => host.Bootstrap());
        host.Context.Shutdown();
    }

    [Fact]
    public void OrigoHost_Dispose_ConsoleClearFailure_RemainsRetryable()
    {
        var input = new DisposeThrowingConsoleInput();
        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            ConsoleInput = input,
            ConsoleOutputChannel = new ConsoleOutputChannel(),
            AutoDiscoverStrategies = false,
        });

        var first = Assert.Throws<InvalidOperationException>(() => host.Dispose());
        Assert.Contains("console clear failed", first.Message, StringComparison.OrdinalIgnoreCase);

        input.ThrowOnClear = false;
        host.Dispose();
        Assert.Throws<InvalidOperationException>(() => host.Bootstrap());
    }

    private sealed class DisposeThrowingConsoleInput : IConsoleInputSource
    {
        public bool ThrowOnClear { get; set; } = true;

        public bool TryDequeueCommand([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? line)
        {
            line = null;
            return false;
        }

        public void Enqueue(string line)
        {
        }

        public void Clear()
        {
            if (ThrowOnClear)
                throw new InvalidOperationException("console clear failed");
        }
    }

    [Fact]
    public void OrigoHost_ShouldRegisterCustomConsoleHandlerThroughStableRuntime()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            ConsoleInput = input,
            ConsoleOutputChannel = output,
            AutoDiscoverStrategies = false,
        });

        host.Runtime.RegisterConsoleCommandHandler(new HostProbeCommandHandler());

        var outputLines = new List<string>();
        var subscription = output.Subscribe(outputLines.Add);
        input.Enqueue("host_probe value");
        host.DriveFrame(0.016);
        output.Unsubscribe(subscription);

        Assert.Contains("host_probe:value", outputLines);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OrigoHost_ShouldFailFastOnHalfConfiguredConsole(bool inputOnly)
    {
        var options = new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            AutoDiscoverStrategies = false,
            ConsoleInput = inputOnly ? new ConsoleInputBuffer() : null,
            ConsoleOutputChannel = inputOnly ? null : new ConsoleOutputChannel(),
        };

        var exception = Assert.Throws<ArgumentException>(() => OrigoHost.Create(options));
        Assert.Contains("together", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OrigoHost_ShouldFailFastWhenRegisteringConsoleHandlerWithoutConsoleChannels()
    {
        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            AutoDiscoverStrategies = false,
        });

        var exception = Assert.Throws<InvalidOperationException>(() =>
            host.Runtime.RegisterConsoleCommandHandler(new HostProbeCommandHandler()));
        Assert.Contains("console", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<ArgumentNullException>(() => host.Runtime.RegisterConsoleCommandHandler(null!));
    }

    [Fact]
    public void CoreShellPublicSignatures_ShouldNotExposeKernelTypes()
    {
        var exported = typeof(OrigoHost).Assembly.GetExportedTypes();
        foreach (var type in exported)
        {
            AssertNotKernel(type);
            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                switch (member)
                {
                    case PropertyInfo property:
                        AssertNotKernel(property.PropertyType);
                        break;
                    case MethodInfo method:
                        AssertNotKernel(method.ReturnType);
                        foreach (var parameter in method.GetParameters())
                            AssertNotKernel(parameter.ParameterType);
                        break;
                    case FieldInfo field:
                        AssertNotKernel(field.FieldType);
                        break;
                    case ConstructorInfo constructor:
                        foreach (var parameter in constructor.GetParameters())
                            AssertNotKernel(parameter.ParameterType);
                        break;
                    case EventInfo evt when evt.EventHandlerType is not null:
                        AssertNotKernel(evt.EventHandlerType);
                        break;
                }
            }
        }
    }

    private static void AssertNotKernel(Type type) => AssertNotKernel(type, []);

    private static void AssertNotKernel(Type type, HashSet<Type> visited)
    {
        if (!visited.Add(type))
            return;

        if (type.IsGenericParameter)
        {
            foreach (var constraint in type.GetGenericParameterConstraints())
                AssertNotKernel(constraint, visited);
            return;
        }

        if (type.HasElementType)
        {
            AssertNotKernel(type.GetElementType()!, visited);
            return;
        }

        var assemblyName = type.Assembly.GetName().Name;
        Assert.False(
            string.Equals(assemblyName, "Origo.Core.Kernel", StringComparison.Ordinal),
            $"Kernel type '{type.FullName}' leaked into the Core shell public signature.");

        if (type.IsGenericType)
            foreach (var argument in type.GetGenericArguments())
                AssertNotKernel(argument, visited);
    }

    private sealed class HostProbeCommandHandler : ConsoleCommandHandlerBase
    {
        public override string Name => "host_probe";
        public override string HelpText => "host_probe <value>";
        public override int MinPositionalArgs => 1;
        public override int MaxPositionalArgs => 1;

        protected override bool ExecuteCore(
            CommandInvocation invocation,
            IConsoleOutputChannel output,
            out string? error)
        {
            output.Publish($"host_probe:{invocation.PositionalArgs[0]}");
            error = null;
            return true;
        }
    }

    [StrategyIndex(Index)]
    private sealed class HostProbeStrategy : LifecycleStrategyBase
    {
        internal const string Index = "test.host_probe";

        public override void AfterSpawn(ISndEntity entity, IStrategyContext ctx) => Increment(entity);

        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx) => Increment(entity);

        private static void Increment(ISndEntity entity)
        {
            var (_, ticks) = entity.TryGetData<int>("host_probe_ticks");
            entity.SetData("host_probe_ticks", ticks + 1);
        }
    }
}

public class AdapterHostKernelPortTests
{
    [Fact]
    public void AdapterHostKernelPort_ShouldBuildRuntimeAndBindSceneHost()
    {
        var options = new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            FileSystem = new MemoryFileSystem(),
            AutoDiscoverStrategies = false,
            SaveRootPath = "saves",
            InitialSaveRootPath = "initial saves",
            EntryConfigPath = "entry.json",
        };
        var sceneHost = new AdapterSceneHostProbe();

        var bundle = AdapterHostKernelPort.CreateRuntime(
            options,
            sceneHost,
            "saves/system.json",
            static (_, _) => { });

        Assert.IsType<IOrigoRuntime>(bundle.Runtime, exactMatch: false);
        Assert.True(sceneHost.RuntimeBound, "the port must bind the runtime and observer topology");
        Assert.Same(bundle.ConsoleInput, bundle.Runtime.ConsoleInput);
        Assert.Same(bundle.ConsoleOutputChannel, bundle.Runtime.ConsoleOutputChannel);

        var context = AdapterHostKernelPort.CreateContext(
            bundle,
            new OrigoHostOptions
            {
                Meta = options.Meta,
                SaveRootPath = "saves",
                InitialSaveRootPath = "initial saves",
                EntryConfigPath = "entry.json",
                AutoDiscoverStrategies = false,
            });

        Assert.Same(context, sceneHost.BoundContext);
        Assert.True(sceneHost.ContextBound, "the port must bind the SND context to the scene host");
        Assert.NotNull(sceneHost.BoundHookContexts.Strategy);
        Assert.NotNull(sceneHost.BoundHookContexts.BeforeSave);
        Assert.NotNull(sceneHost.BoundHookContexts.BeforeQuit);
    }

    [Fact]
    public void AdapterHostKernelPort_ShouldRejectSceneHostWithoutRuntimeBinder()
    {
        var options = new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            FileSystem = new MemoryFileSystem(),
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            AdapterHostKernelPort.CreateRuntime(options, new UnbindableSceneHost(), "saves/system.json"));

        Assert.Contains("ISndSceneHostRuntimeBinder", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AdapterHostKernelPort_ShouldRejectSceneHostWithoutContextBinder()
    {
        var options = new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            FileSystem = new MemoryFileSystem(),
        };
        var sceneHost = new RuntimeBindOnlySceneHost();
        var bundle = AdapterHostKernelPort.CreateRuntime(options, sceneHost, "saves/system.json");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            AdapterHostKernelPort.CreateContext(
                bundle,
                new OrigoHostOptions
                {
                    Meta = options.Meta,
                    SaveRootPath = "saves",
                    InitialSaveRootPath = "initial saves",
                    EntryConfigPath = "entry.json",
                }));

        Assert.Contains("ISndContextAttachableSceneHost", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AdapterHostKernelPort_ShouldRejectMissingFileSystem()
    {
        var options = new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            AdapterHostKernelPort.CreateRuntime(options, new AdapterSceneHostProbe(), "saves/system.json"));

        Assert.Contains("FileSystem", exception.Message, StringComparison.Ordinal);
    }

    private sealed class AdapterSceneHostProbe
        : ISndSceneHost, ISndSceneHostRuntimeBinder, ISndContextAttachableSceneHost
    {
        public bool RuntimeBound { get; private set; }
        public bool ContextBound { get; private set; }
        public ISndContext? BoundContext { get; private set; }
        public SndHookContexts BoundHookContexts { get; private set; }

        public void BindRuntimeDependencies(SndWorld world, ILogger logger)
        {
            ArgumentNullException.ThrowIfNull(world);
            ArgumentNullException.ThrowIfNull(logger);
            RuntimeBound = true;
        }

        public void BindContext(ISndContext context, SndHookContexts hookContexts)
        {
            ArgumentNullException.ThrowIfNull(context);
            BoundContext = context;
            BoundHookContexts = hookContexts;
            ContextBound = true;
        }

        public IReadOnlyCollection<ISndEntity> GetEntities() => [];

        public ISndEntity? FindByName(string name) => null;
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByData<T>(string dataKey, T expectedValue) => [];
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByStrategy(string strategyIndex) => [];

        public IReadOnlyList<SndMetaData> BuildMetaList() => [];

        public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList)
        {
        }

        public void RemoveAllEntities()
        {
        }

        public void ProcessAll(double delta)
        {
        }

        public void RemoveEntity(string name)
        {
        }

        public void RequestKillEntity(string name)
        {
        }

        public ISndEntity CreateEntity(SndMetaData metaData) => throw new NotSupportedException();
    }

    private sealed class RuntimeBindOnlySceneHost : ISndSceneHost, ISndSceneHostRuntimeBinder
    {
        public void BindRuntimeDependencies(SndWorld world, ILogger logger)
        {
            ArgumentNullException.ThrowIfNull(world);
            ArgumentNullException.ThrowIfNull(logger);
        }

        public IReadOnlyCollection<ISndEntity> GetEntities() => [];

        public ISndEntity? FindByName(string name) => null;
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByData<T>(string dataKey, T expectedValue) => [];
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByStrategy(string strategyIndex) => [];

        public IReadOnlyList<SndMetaData> BuildMetaList() => [];

        public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList)
        {
        }

        public void RemoveAllEntities()
        {
        }

        public void ProcessAll(double delta)
        {
        }

        public void RemoveEntity(string name)
        {
        }

        public void RequestKillEntity(string name)
        {
        }

        public ISndEntity CreateEntity(SndMetaData metaData) => throw new NotSupportedException();
    }

    private sealed class UnbindableSceneHost : ISndSceneHost
    {
        public IReadOnlyCollection<ISndEntity> GetEntities() => [];

        public ISndEntity? FindByName(string name) => null;
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByData<T>(string dataKey, T expectedValue) => [];
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByStrategy(string strategyIndex) => [];

        public IReadOnlyList<SndMetaData> BuildMetaList() => [];

        public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList)
        {
        }

        public void RemoveAllEntities()
        {
        }

        public void ProcessAll(double delta)
        {
        }

        public void RemoveEntity(string name)
        {
        }

        public void RequestKillEntity(string name)
        {
        }

        public ISndEntity CreateEntity(SndMetaData metaData) => throw new NotSupportedException();
    }
}
