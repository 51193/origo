using System;
using System.Collections.Generic;
using Godot;
using Origo.Core;
using Origo.Core.Snd;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Blackboard;
using Origo.Core.DataSource;
using Origo.Core.Runtime;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Runtime.Console;
using Origo.Core.Serialization;
using Origo.Core.Snd.Metadata;
using Origo.GodotAdapter.Console;
using Origo.GodotAdapter.Integration.Tests.Runner;
using Origo.GodotAdapter.Integration.Tests.TestSupport;
using Origo.GodotAdapter.Snd;

namespace Origo.GodotAdapter.Integration.Tests;

public class AdapterCommandHandlerIntegrationTests : IDeferredTestFixture, IDisposable
{
    private readonly List<Node> _rootNodes = [];
    private Node _root = null!;
    private int _frame;

    public bool IsComplete => _frame >= 1;
    public void Setup() => _frame = 0;
    public void AdvanceFrame() => _frame++;

    public void Dispose()
    {
        foreach (var node in _rootNodes)
            IntegrationTestRunner.FreeNode(node);
        _rootNodes.Clear();
        GC.SuppressFinalize(this);
    }

    private void TrackNode(Node node) => _rootNodes.Add(node);

    private static OrigoRuntime CreateRuntimeWithMockSession(ISndEntity? entityToFind)
    {
        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        var sessionManager = new StubSessionManager(entityToFind);
        harness.Runtime.SetSessionManagerProvider(() => sessionManager);
        return harness.Runtime;
    }

    private static void SetupEntity(GodotSndEntity entity, string name)
    {
        entity.Name = name;
        ((IEntityLifecycle)entity).RecoverForLifecycle(new SndMetaData
        {
            Name = name,
            NodeMetaData = new NodeMetaData(),
            StrategyMetaData = new StrategyMetaData()
        });
    }

    [DeferredTest(Description = "TreeDebug handler prints node tree for valid entity")]
    public void TreeDebug_ValidEntity_PrintsTree()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "test_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        var child1 = new Node { Name = "ChildA" };
        entity.AddChild(child1);

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new TreeDebugCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "tree_debug",
            PositionalArgs = ["test_entity"],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out var error);
        IntegrationTestRunner.Assert(success, "TryExecute should succeed.");
        IntegrationTestRunner.AssertNotEmpty(output.PublishedLines, "output.PublishedLines");
        IntegrationTestRunner.AssertContains("ChildA", string.Join("\n", output.PublishedLines), "output");
    }

    [DeferredTest(Description = "TreeDebug handler errors on unknown entity")]
    public void TreeDebug_UnknownEntity_ReturnsError()
    {
        var runtime = CreateRuntimeWithMockSession(null);
        var handler = new TreeDebugCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "tree_debug",
            PositionalArgs = ["nonexistent"],
            NamedArgs = new Dictionary<string, string>()
        };
        var success = handler.TryExecute(invocation, output, out _);
        IntegrationTestRunner.Assert(!success, "TryExecute should fail for unknown entity.");
    }

    [DeferredTest(Description = "PressButton handler emits button Pressed signal")]
    public void PressButton_EmitsPressedSignal()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "button_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        var button = new Button { Name = "TestBtn" };
        entity.AddChild(button);

        var pressed = false;
        button.Pressed += () => pressed = true;

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new PressButtonCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "press_button",
            PositionalArgs = ["button_entity", "TestBtn"],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out var error);
        IntegrationTestRunner.Assert(success, "TryExecute should succeed.");
        IntegrationTestRunner.Assert(pressed, "Button Pressed signal should fire.");
    }

    [DeferredTest(Description = "PressButton handler errors on unknown button path")]
    public void PressButton_UnknownButtonPath_ReturnsError()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "no_btn_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new PressButtonCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "press_button",
            PositionalArgs = ["no_btn_entity", "NoSuchButton"],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out var error);
        IntegrationTestRunner.Assert(!success, "TryExecute should fail for unknown button path.");
    }

    [DeferredTest(Description = "CameraView handler produces output in headless mode")]
    public void CameraView_ProducesOutputInHeadless()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "cam_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        var node3d = new Node3D { Name = "VisibleThing", Position = new Vector3(0, 1, -10) };
        entity.AddChild(node3d);

        var camera = new Camera3D { Name = "TestCamera", Current = true, Position = new Vector3(0, 0, 0) };
        _root.AddChild(camera);
        TrackNode(camera);

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new CameraViewCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "camera_view",
            PositionalArgs = [],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out var error);
        IntegrationTestRunner.Assert(success, "TryExecute should succeed in headless.");
        IntegrationTestRunner.AssertNotEmpty(output.PublishedLines, "output.PublishedLines");
    }

    [DeferredTest(Description = "CameraView reports an existing entity with no visible nodes as visible-none, not entity-none")]
    public void CameraView_EntityWithNoVisibleNodes_ReportsVisibleNone()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "empty_cam_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        var camera = new Camera3D { Name = "EmptyTestCamera", Current = true, Position = Vector3.Zero };
        _root.AddChild(camera);
        TrackNode(camera);

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new CameraViewCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "camera_view",
            PositionalArgs = [],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out _);
        var text = string.Join("\n", output.PublishedLines);
        IntegrationTestRunner.Assert(success, "TryExecute should succeed in headless.");
        IntegrationTestRunner.AssertContains("No visible entity nodes under the current camera.", text, "output");
        IntegrationTestRunner.Assert(!text.Contains("No Godot entities available", StringComparison.Ordinal),
            "an existing entity must not be reported as absent");
    }

    [DeferredTest(Description = "CameraView filters hidden 3D and UI nodes instead of reporting them as visible")]
    public void CameraView_HiddenNodes_AreNotReportedAsVisible()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "hidden_node_cam_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        var visiblePanel = new Control { Name = "VisiblePanel" };
        entity.AddChild(visiblePanel);
        var hidden3D = new Node3D { Name = "HiddenThing", Position = new Vector3(0, 0, -10), Visible = false };
        entity.AddChild(hidden3D);
        var hiddenPanel = new Control { Name = "HiddenPanel", Visible = false };
        entity.AddChild(hiddenPanel);

        var camera = new Camera3D { Name = "VisibilityFilterCamera", Current = true, Position = Vector3.Zero };
        _root.AddChild(camera);
        TrackNode(camera);

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new CameraViewCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "camera_view",
            PositionalArgs = [],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out _);
        var text = string.Join("\n", output.PublishedLines);
        IntegrationTestRunner.Assert(success, "TryExecute should succeed in headless.");
        IntegrationTestRunner.AssertContains("VisiblePanel", text, "output");
        IntegrationTestRunner.Assert(!text.Contains("HiddenThing", StringComparison.Ordinal),
            "a hidden 3D node must not be reported as visible");
        IntegrationTestRunner.Assert(!text.Contains("HiddenPanel", StringComparison.Ordinal),
            "a hidden UI node must not be reported as visible");
        IntegrationTestRunner.AssertContains("visible from 1 entities", text, "output");
    }

    [DeferredTest(Description = "CameraView filters nodes hidden by an ancestor instead of reporting them as visible")]
    public void CameraView_HiddenAncestors_AreNotReportedAsVisible()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "hidden_ancestor_cam_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        // A visible 3D child under a hidden 3D ancestor is not rendered, so it
        // must be filtered by the ancestor's visibility and not counted as 3D.
        var hidden3DAncestor = new Node3D
        {
            Name = "Hidden3DAncestor",
            Position = new Vector3(0, 0, -10),
            Visible = false
        };
        entity.AddChild(hidden3DAncestor);
        hidden3DAncestor.AddChild(new Node3D { Name = "Visible3DChild", Position = new Vector3(0, 0, -10) });

        // A visible Control child under a hidden CanvasItem ancestor is not
        // drawn, so it must be filtered by the ancestor's visibility too.
        var hiddenUiAncestor = new Control { Name = "HiddenUiAncestor", Visible = false };
        entity.AddChild(hiddenUiAncestor);
        hiddenUiAncestor.AddChild(new Control { Name = "VisibleUiChild" });

        // Positive control: only this node may be reported and counted.
        var visiblePanel = new Control { Name = "AncestorProbePanel" };
        entity.AddChild(visiblePanel);

        var camera = new Camera3D { Name = "HiddenAncestorCamera", Current = true, Position = Vector3.Zero };
        _root.AddChild(camera);
        TrackNode(camera);

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new CameraViewCommandHandler(runtime);
        var output = new StubConsoleOutput();

        var invocation = new CommandInvocation
        {
            Command = "camera_view",
            PositionalArgs = [],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out _);
        var text = string.Join("\n", output.PublishedLines);
        IntegrationTestRunner.Assert(success, "TryExecute should succeed in headless.");
        IntegrationTestRunner.AssertContains("AncestorProbePanel", text, "output");
        IntegrationTestRunner.Assert(!text.Contains("Hidden3DAncestor", StringComparison.Ordinal),
            "a node hidden by an ancestor must not be reported as visible");
        IntegrationTestRunner.Assert(!text.Contains("Visible3DChild", StringComparison.Ordinal),
            "a visible 3D child of a hidden 3D ancestor must not be reported as visible");
        IntegrationTestRunner.Assert(!text.Contains("HiddenUiAncestor", StringComparison.Ordinal),
            "a hidden CanvasItem ancestor must not be reported as visible");
        IntegrationTestRunner.Assert(!text.Contains("VisibleUiChild", StringComparison.Ordinal),
            "a visible Control child of a hidden CanvasItem ancestor must not be reported as visible");
        IntegrationTestRunner.AssertContains("1 nodes (0 3D, 1 UI) visible from 1 entities.", text, "output");
    }

    [DeferredTest(Description = "PressButton rejects a button outside the target entity's subtree")]
    public void PressButton_OutsideEntity_Rejected()
    {
        _root = ((SceneTree)Engine.GetMainLoop()).Root;

        using var harness = new IntegrationTestHarness();
        harness.BindRuntimeDependencies();
        harness.BindContext();
        var entity = GodotSndEntity.Create(
            harness.SndWorld, SndHookContextSource.Require(harness.SndManager.Context!), harness.Logger,
            harness.SndManager.GetObserverTopology(), _ => new StubNodeFactory());
        SetupEntity(entity, "bounded_button_entity");
        _root.AddChild(entity);
        TrackNode(entity);

        var outside = new Button { Name = "OutsideButton" };
        _root.AddChild(outside);
        TrackNode(outside);
        var pressed = false;
        outside.Pressed += () => pressed = true;

        var runtime = CreateRuntimeWithMockSession(entity);
        var handler = new PressButtonCommandHandler(runtime);
        var output = new StubConsoleOutput();
        var invocation = new CommandInvocation
        {
            Command = "press_button",
            PositionalArgs = ["bounded_button_entity", outside.GetPath().ToString()],
            NamedArgs = new Dictionary<string, string>()
        };

        var success = handler.TryExecute(invocation, output, out var error);
        IntegrationTestRunner.Assert(!success, "a button outside the entity must be rejected.");
        IntegrationTestRunner.Assert(!pressed, "the outside button must not be pressed.");
        IntegrationTestRunner.AssertContains("under entity", error ?? string.Empty, "error");
    }

    private sealed class StubSessionManager(ISndEntity? entity) : ISessionManagerFrameDriver
    {
        public event System.Action<ISessionRun?>? ForegroundSessionChanged { add { } remove { } }
        public ISessionRun? ForegroundSession => entity != null ? new StubForegroundSession(entity) : null;
        public ISessionRun? TryGet(string key) => null;
        public bool Contains(string key) => false;
        public ISessionRun CreateBackgroundSession(string key, string levelId, bool syncProcess = false)
            => new StubForegroundSession(entity!);
        public void DestroySession(string key) { }
        public void ProcessAllSessions(double delta, bool includeForeground = false) { }
        public void KillPendingAllSessions() { }
        public void SpawnPendingAllSessions() { }
        public IReadOnlyCollection<string> Keys => [];
        public bool CanCreateSessions => true;
    }

    private sealed class StubForegroundSession(ISndEntity entity) : ISessionRun
    {
        public IBlackboard SessionBlackboard => new Blackboard();
        public string LevelId => "test_level";
        public bool IsFrontSession => true;
        public IStateMachineContainer SessionStateMachines => null!;
        public ISessionManager SessionManager => new StubSessionManager(entity);
        public ISndEntity? FindByName(string name) => entity;
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByData<T>(string dataKey, T expectedValue) => [];
        public System.Collections.Generic.IReadOnlyList<Origo.Core.Abstractions.Entity.ISndEntity> FindByStrategy(string strategyIndex) => [];
        public void SetRuntimeService<TService>(TService service) where TService : class => throw new System.NotSupportedException();
        public bool TryGetRuntimeService<TService>([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TService? service) where TService : class { service = null; return false; }
        public bool RemoveRuntimeService<TService>() where TService : class => false;
        public IReadOnlyCollection<ISndEntity> GetEntities() => [entity];
        public ISndEntity Spawn(SndMetaData meta) => entity;
        public void SpawnMany(params SndMetaData[] metaList) { }
        public void RequestSpawn(SndMetaData meta) { }
        public void RequestSpawnMany(params SndMetaData[] metaList) { }
        public void RequestKillEntity(string entityName) { }
        public void Dispose() { }
    }
}
