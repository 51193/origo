using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Console;
using Origo.Core.Runtime;
using Origo.Core.Runtime.Console;
using Xunit;

namespace Origo.Core.Tests;

public class ConsoleCommandExtendedTests
{
    private static (OrigoRuntime runtime, ConsoleInputBuffer input, ConsoleOutputChannel output, List<string> messages)
        CreateConsoleRuntime()
    {
        var logger = new TestLogger();
        var sceneHost = new TestSndSceneHost();
        var tm = new TypeStringMapping();
        var bb = new Blackboard.Blackboard();
        var consoleInput = new ConsoleInputBuffer();
        var consoleOutput = new ConsoleOutputChannel();

        var runtime = TestFactory.CreateRuntime(logger, sceneHost, tm, bb, consoleInput, consoleOutput);

        var messages = new List<string>();
        consoleOutput.Subscribe(messages.Add);

        return (runtime, consoleInput, consoleOutput, messages);
    }

    [Fact]
    public void ProcessPending_ExecutesAtMost256CommandsPerFrame()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();
        for (var i = 0; i < 300; i++)
            input.Enqueue("help");

        runtime.Console!.ProcessPending();

        Assert.Equal(256, messages.FindAll(m => m.Contains("Available commands", StringComparison.Ordinal)).Count);

        runtime.Console.ProcessPending();
        Assert.Equal(300, messages.FindAll(m => m.Contains("Available commands", StringComparison.Ordinal)).Count);
    }

    // ── help ──

    [Fact]
    public void HelpCommand_ListsAllRegisteredCommands()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("help");
        runtime.Console!.ProcessPending();

        Assert.Contains(messages, m => m.Contains("Available commands"));
        var allOutput = string.Join("\n", messages);
        Assert.Contains("help", allOutput);
        Assert.Contains("spawn", allOutput);
        Assert.Contains("snd_count", allOutput);
    }

    // ── find_entity ──

    [Fact]
    public void FindEntityCommand_NotFound_ReportsNotFound()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("find_entity ghost");
        runtime.Console!.ProcessPending();

        Assert.Single(messages);
        Assert.Contains("not found", messages[0]);
    }

    [Fact]
    public void FindEntityCommand_MissingArg_ReportsUsage()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("find_entity");
        runtime.Console!.ProcessPending();

        Assert.Single(messages);
        Assert.Contains(ConsoleMessages.InvalidArgumentCount, messages[0]);
    }

    // ── request_clear_entities ──

    [Fact]
    public void ClearEntitiesCommand_ClearsAll()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        TestFactory.BootstrapForegroundSession(runtime);
        input.Enqueue("kill_all");
        runtime.Console!.ProcessPending();

        Assert.Single(messages);
        Assert.Contains("Marked 0 of 0 entities for kill (deferred to end of frame).", messages[0]);
    }

    // ── bb_set / bb_get / bb_keys ──

    [Fact]
    public void BlackboardSetGet_RoundTrip()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_set system score 42");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("score = 42", messages[0]);

        messages.Clear();
        input.Enqueue("bb_get system score");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("score", messages[0]);
        Assert.Contains("42", messages[0]);
    }

    [Fact]
    public void BlackboardSetGet_StringValue()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_set system name Alice");
        runtime.Console!.ProcessPending();
        messages.Clear();

        input.Enqueue("bb_get system name");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("Alice", messages[0]);
    }

    [Fact]
    public void BlackboardSetGet_BoolValue()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_set system flag true");
        runtime.Console!.ProcessPending();
        messages.Clear();

        input.Enqueue("bb_get system flag");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("True", messages[0]);
        Assert.Contains("Boolean", messages[0]);
    }

    [Fact]
    public void BlackboardKeys_ListsKeys()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_set system k1 a");
        runtime.Console!.ProcessPending();
        input.Enqueue("bb_set system k2 b");
        runtime.Console!.ProcessPending();
        messages.Clear();

        input.Enqueue("bb_keys system");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("k1", messages[0]);
        Assert.Contains("k2", messages[0]);
    }

    [Fact]
    public void BlackboardKeys_EmptyBlackboard()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_keys system");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("empty", messages[0]);
    }

    [Fact]
    public void BlackboardGet_MissingKey_ReportsNotFound()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_get system missing");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("not found", messages[0]);
    }

    [Fact]
    public void BlackboardSet_InvalidLayer_ReportsError()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_set invalid k v");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains("Unsupported", messages[0]);
    }

    [Fact]
    public void BlackboardGet_MissingArgs_ReportsUsage()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_get");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains(ConsoleMessages.InvalidArgumentCount, messages[0]);
    }

    [Fact]
    public void BlackboardSet_MissingArgs_ReportsUsage()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_set system");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains(ConsoleMessages.InvalidArgumentCount, messages[0]);
    }

    [Fact]
    public void BlackboardKeys_MissingArgs_ReportsUsage()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_keys");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Contains(ConsoleMessages.InvalidArgumentCount, messages[0]);
    }

    [Fact]
    public void BlackboardCommands_ProgressAndSessionInactive_ReportErrorsWithoutThrowing()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("bb_get progress k");
        input.Enqueue("bb_set progress k 1");
        input.Enqueue("bb_keys progress");
        input.Enqueue("bb_get session k");
        input.Enqueue("bb_set session k 1");
        input.Enqueue("bb_keys session");
        input.Enqueue("bb_set system ok 1");

        runtime.Console!.ProcessPending();

        Assert.Equal(7, messages.Count);
        for (var i = 0; i < 3; i++)
            Assert.Contains("No active progress blackboard", messages[i]);
        for (var i = 3; i < 6; i++)
            Assert.Contains("No active foreground session blackboard", messages[i]);
        Assert.Contains("[system] ok = 1", messages[6]);
    }

    [Fact]
    public void BlackboardCommands_ProgressAndSessionLayers_ReadWriteListAndFailAfterShutdown()
    {
        var fs = new MemoryFileSystem();
        fs.WriteAllText("/res/entry.json",
            """{"main_menu_level":"start","levels":{"start":{"snd_scene":"/res/initial/levels/start/snd_scene.json"}}}""",
            true);
        fs.WriteAllText("/res/initial/levels/start/snd_scene.json", """[]""", true);
        fs.WriteAllText("/res/initial/progress.json", """{"blackboard":{},"state_machines":{}}""", true);

        var consoleInput = new ConsoleInputBuffer();
        var consoleOutput = new ConsoleOutputChannel();

        using var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Test", "0.0.1", "Test"),
            FileSystem = fs,
            SaveRootPath = "/saves",
            InitialSaveRootPath = "/res/initial",
            EntryConfigPath = "/res/entry.json",
            AutoDiscoverStrategies = false,
            ConsoleInput = consoleInput,
            ConsoleOutputChannel = consoleOutput
        });

        var messages = new List<string>();
        host.Context.Runtime.SubscribeConsoleOutput(messages.Add);

        host.Context.Bootstrap();
        host.DriveFrame(0.016);
        messages.Clear();

        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_set progress quest_stage 3"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_get progress quest_stage"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_keys progress"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_set session turn_active true"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_get session turn_active"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_keys session"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_set progress origo.session_topology tampered"));
        Assert.True(host.Context.Runtime.TrySubmitConsoleCommand("bb_set system origo.active_save_id 001"));
        host.DriveFrame(0.016);

        Assert.Contains(messages, m => m.Contains("[progress] quest_stage = 3 (type: Int32)"));
        Assert.Contains(messages, m => m.Contains("[progress] Keys") && m.Contains("quest_stage"));
        Assert.Contains(messages, m => m.Contains("[session] turn_active = True (type: Boolean)"));
        Assert.Contains(messages, m => m.Contains("[session] Keys") && m.Contains("turn_active"));
        Assert.Contains(messages, m => m.Contains("reserved framework key 'origo.session_topology'"));
        Assert.Contains(messages, m => m.Contains("reserved framework key 'origo.active_save_id'"));

        var (pFound, pVal) = host.Context.State.ProgressBlackboard!.TryGet<int>("quest_stage");
        Assert.True(pFound);
        Assert.Equal(3, pVal);

        var (sFound, sVal) = host.Runtime.SessionManager.ForegroundSession!.SessionBlackboard.TryGet<bool>("turn_active");
        Assert.True(sFound);
        Assert.True(sVal);

        // After shutdown, progress and session blackboards are no longer active.
        host.Context.Shutdown();
        messages.Clear();

        consoleInput.Enqueue("bb_get progress quest_stage");
        consoleInput.Enqueue("bb_get session turn_active");
        host.DriveFrame(0.016);

        Assert.Contains(messages, m => m.Contains("No active progress blackboard"));
        Assert.Contains(messages, m => m.Contains("No active foreground session blackboard"));
    }

    // ── RegisterHandler ──

    [Fact]
    public void RegisterHandler_LateRegistration_CommandAvailable()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        input.Enqueue("help");
        runtime.Console!.ProcessPending();

        // register a custom handler
        runtime.Console.RegisterHandler(new TestPingHandler());
        messages.Clear();

        input.Enqueue("ping");
        runtime.Console!.ProcessPending();
        Assert.Single(messages);
        Assert.Equal("pong", messages[0]);

        // help should now include ping
        messages.Clear();
        input.Enqueue("help");
        runtime.Console.ProcessPending();
        var allOutput = string.Join("\n", messages);
        Assert.Contains("ping", allOutput);
    }

    // ── GetRegisteredNames ──

    [Fact]
    public void GetRegisteredNames_ReturnsSortedNames()
    {
        var router = new ConsoleCommandRouter();
        router.Register(new TestPingHandler());

        var names = router.GetRegisteredNames();
        Assert.Contains("ping", names);
    }

    // ── ConsoleCommandHandlerBase argument validation ──

    [Fact]
    public void ConsoleCommandHandlerBase_TooFewArgs_ReturnsErrorWithHelpText()
    {
        var handler = new TestMinMaxHandler(2, 3);
        var invocation = new CommandInvocation
        {
            Command = "test_minmax",
            PositionalArgs = ["a"],
            NamedArgs = new Dictionary<string, string>()
        };
        var output = new ConsoleOutputChannel();
        var result = handler.TryExecute(invocation, output, out var error);

        Assert.False(result);
        Assert.NotNull(error);
        Assert.Contains(ConsoleMessages.InvalidArgumentCount, error);
        Assert.Contains(handler.HelpText, error);
    }

    [Fact]
    public void ConsoleCommandHandlerBase_TooManyArgs_ReturnsErrorWithHelpText()
    {
        var handler = new TestMinMaxHandler(0, 1);
        var invocation = new CommandInvocation
        {
            Command = "test_minmax",
            PositionalArgs = ["a", "b"],
            NamedArgs = new Dictionary<string, string>()
        };
        var output = new ConsoleOutputChannel();
        var result = handler.TryExecute(invocation, output, out var error);

        Assert.False(result);
        Assert.NotNull(error);
        Assert.Contains(ConsoleMessages.InvalidArgumentCount, error);
    }

    [Fact]
    public void ConsoleCommandHandlerBase_ExactArgs_Succeeds()
    {
        var handler = new TestMinMaxHandler(2, 2);
        var invocation = new CommandInvocation
        {
            Command = "test_minmax",
            PositionalArgs = ["a", "b"],
            NamedArgs = new Dictionary<string, string>()
        };
        var output = new ConsoleOutputChannel();
        var messages = new List<string>();
        output.Subscribe(messages.Add);

        var result = handler.TryExecute(invocation, output, out var error);

        Assert.True(result);
        Assert.Null(error);
        Assert.Contains("ok", messages);
    }

    [Fact]
    public void ConsoleCommandHandlerBase_UnlimitedMax_AcceptsAnyCount()
    {
        var handler = new TestMinMaxHandler(0, -1);
        var invocation = new CommandInvocation
        {
            Command = "test_minmax",
            PositionalArgs = ["a", "b", "c", "d", "e"],
            NamedArgs = new Dictionary<string, string>()
        };
        var output = new ConsoleOutputChannel();
        var messages = new List<string>();
        output.Subscribe(messages.Add);

        var result = handler.TryExecute(invocation, output, out var error);

        Assert.True(result);
        Assert.Null(error);
        Assert.Contains("ok", messages);
    }

    [Fact]
    public void HelpCommand_ShowsHelpTextForEachCommand()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();

        runtime.Console!.RegisterHandler(new TestPingHandler());

        input.Enqueue("help");
        runtime.Console.ProcessPending();

        var allOutput = string.Join("\n", messages);

        // Built-in commands should have their help text displayed
        Assert.Contains("help", allOutput);
        Assert.Contains("spawn", allOutput);

        // The custom handler's HelpText should appear
        Assert.Contains("ping — test command.", allOutput);
    }

    [Fact]
    public void SpawnCommand_NamedArgs_SpawnsEntity()
    {
        var fs = new MemoryFileSystem();
        fs.SeedFile("maps/t.map", "tpl: templates/x.json");
        fs.SeedFile("templates/x.json",
            """
            {
              "name": "X",
              "node": { "pairs": {} },
              "strategy": { "lifecycle_indices": [] },
              "data": { "pairs": {} }
            }
            """);

        var logger = new TestLogger();
        var sceneHost = new TestSndSceneHost();
        var tm = new TypeStringMapping();
        var bb = new Blackboard.Blackboard();
        var consoleInput = new ConsoleInputBuffer();
        var consoleOutput = new ConsoleOutputChannel();
        var runtime = TestFactory.CreateRuntime(logger, sceneHost, tm, bb,
            consoleInput, consoleOutput, TestFactory.CreateIoGateway(fs));

        var messages = new List<string>();
        consoleOutput.Subscribe(messages.Add);

        runtime.SndWorld.LoadTemplates("maps/t.map", logger);

        TestFactory.BootstrapForegroundSession(runtime);
        consoleInput.Enqueue("spawn name=Ent1 template=tpl");
        runtime.Console!.ProcessPending();

        Assert.Contains(messages, m => m.Contains("Spawned 'Ent1'", StringComparison.Ordinal));
    }

    [Fact]
    public void SpawnCommand_NamedMissingTemplate_ReportsError()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();
        input.Enqueue("spawn name=only");
        runtime.Console!.ProcessPending();
        Assert.Contains(messages, m => m.Contains("template", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SpawnCommand_PositionalWrongCount_ReportsUsage()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();
        input.Enqueue("spawn onearg");
        runtime.Console!.ProcessPending();
        Assert.Contains(messages, m => m.Contains("Usage", StringComparison.Ordinal));
    }

    [Fact]
    public void SpawnCommand_PositionalSingleArg_ReportsUsage()
    {
        var (runtime, input, _, messages) = CreateConsoleRuntime();
        input.Enqueue("spawn   tplkey");
        runtime.Console!.ProcessPending();
        Assert.Contains(messages, m => m.Contains("Usage", StringComparison.Ordinal));
    }

    // ── Test doubles ──

    private sealed class TestPingHandler : IConsoleCommandHandler
    {
        public string Name => "ping";
        public string HelpText => "ping — test command.";
        public int MinPositionalArgs => 0;
        public int MaxPositionalArgs => 0;

        public bool TryExecute(CommandInvocation invocation, IConsoleOutputChannel outputChannel,
            out string? errorMessage)
        {
            outputChannel.Publish("pong");
            errorMessage = null;
            return true;
        }
    }

    private sealed class TestMinMaxHandler(int min, int max) : ConsoleCommandHandlerBase
    {
        public override string Name => "test_minmax";
        public override string HelpText => "test_minmax <arg1> [arg2] — test handler.";
        public override int MinPositionalArgs { get; } = min;
        public override int MaxPositionalArgs { get; } = max;

        protected override bool ExecuteCore(CommandInvocation invocation, IConsoleOutputChannel outputChannel,
            out string? errorMessage)
        {
            outputChannel.Publish("ok");
            errorMessage = null;
            return true;
        }
    }
}

// ── ConsoleCommandParser ───────────────────────────────────────────────
