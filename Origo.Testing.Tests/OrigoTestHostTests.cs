using System;
using Origo.Core;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Runtime.Console;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Testing.Tests;

public class OrigoTestHostTests
{
    [Fact]
    public void BuildAndBootstrap_DefaultEmptyHost_MountsForegroundSession()
    {
        using var host = OrigoTestHost.CreateBuilder()
            .WithMeta(new OrigoMeta("TestGame", "0.1.0", OrigoMeta.DefaultBanner))
            .BuildAndBootstrap();

        Assert.NotNull(host.Host);
        Assert.NotNull(host.Runtime);
        Assert.NotNull(host.Context);
        Assert.NotNull(host.ForegroundSession);
        Assert.NotNull(host.FileSystem);
        Assert.NotNull(host.Logger);
        Assert.Null(host.ConsoleInput);
        Assert.Null(host.ConsoleOutput);
        Assert.Empty(host.Context.Persistence.Save.ListSaves());
    }

    [Fact]
    public void WithLevelAndStrategy_RunsLifecycleAndUpdatesEntityData()
    {
        var entity = new SndMetaFluentBuilder("counter")
            .AddLifecycleStrategy("testing.tick_counter")
            .SetData("ticks", 0)
            .Build();

        using var host = OrigoTestHost.CreateBuilder()
            .WithStrategy<TickCounterStrategy>()
            .WithLevel("arena", [entity])
            .WithMainMenuLevel("arena")
            .BuildAndBootstrap(initialFrames: 1);

        var session = host.ForegroundSession!;
        var counter = session.FindByName("counter");
        Assert.NotNull(counter);
        Assert.True(counter.TryGetData<int>("ticks", out var afterMount));
        Assert.Equal(0, afterMount);

        host.DriveFrames(4);
        Assert.True(counter.TryGetData<int>("ticks", out var afterFour));
        Assert.Equal(4, afterFour);
    }

    [Fact]
    public void WithTemplate_LoadsAndClonesTemplateThroughPublicContentSurface()
    {
        var template = new SndMetaFluentBuilder("HeroTemplate")
            .SetData("hp", 120)
            .Build();

        using var host = OrigoTestHost.CreateBuilder()
            .WithTemplate("hero", template)
            .BuildAndBootstrap();

        var clonedMeta = host.Context.Content.Template.CloneTemplate("hero", "Hero_1");
        var spawned = host.ForegroundSession!.Spawn(clonedMeta);

        Assert.Equal("Hero_1", spawned.Name);
        Assert.True(spawned.TryGetData<int>("hp", out var hp));
        Assert.Equal(120, hp);
    }

    [Fact]
    public void WithConsoleAndHandler_ExecutesCommandsAndCapturesOutput()
    {
        using var host = OrigoTestHost.CreateBuilder()
            .WithConsole()
            .WithConsoleCommandHandler(new PingCommandHandler())
            .BuildAndBootstrap();

        Assert.NotNull(host.ConsoleInput);
        Assert.NotNull(host.ConsoleOutput);

        host.SubmitConsoleCommand("ping hello");

        Assert.Contains(host.ConsoleOutput!.SnapshotLines(), line => line.Contains("PONG:hello", StringComparison.Ordinal));
    }

    [Fact]
    public void SubmitConsoleCommand_WithoutConsole_ThrowsFailFast()
    {
        using var host = OrigoTestHost.CreateBuilder().BuildAndBootstrap();

        Assert.Throws<InvalidOperationException>(() => host.SubmitConsoleCommand("help"));
    }

    [Fact]
    public void BuilderOptionsAndValidation_EnforceFailFastAndCustomPaths()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OrigoTestHost.CreateBuilder().BuildAndBootstrap(initialFrames: -1));

        Assert.Throws<ArgumentException>(() =>
            OrigoTestHost.CreateBuilder().WithLevel("a", [], scenePath: "   "));

        Assert.Throws<ArgumentException>(() =>
            OrigoTestHost.CreateBuilder().WithLevelJson("a", "[]", scenePath: ""));

        Assert.Throws<InvalidOperationException>(() =>
            OrigoTestHost.CreateBuilder()
                .WithLevelJson("level_a", "[]")
                .WithMainMenuLevel("missing_level")
                .Build());

        using var host = OrigoTestHost.CreateBuilder()
            .WithEntryConfigPath("custom://entry.json")
            .WithSaveRootPath("custom://saves")
            .WithInitialSaveRootPath("custom://initial")
            .WithSceneAliasMapPath("custom://aliases.json")
            .WithSndTemplateMapPath("custom://templates.json")
            .WithAutoDiscoverStrategies(false)
            .WithDiscoverySkipPrefixes(["System."])
            .WithConverters(_ => { })
            .WithStartupRegistry((_, _) => { })
            .WithLevelJson("custom_level", "[]", "custom://levels/custom_level.json")
            .WithFile("custom://aliases.json", "{}")
            .WithFile("custom://templates.json", "{}")
            .Build();

        host.Bootstrap();
        host.DriveFrame();
        Assert.NotNull(host.ForegroundSession);
        Assert.Throws<ArgumentOutOfRangeException>(() => host.DriveFrames(-1));
    }

    [StrategyIndex("testing.tick_counter")]
    private sealed class TickCounterStrategy : LifecycleStrategyBase
    {
        public override void Process(ISndEntity entity, double delta, IStrategyContext ctx)
        {
            entity.TryGetData<int>("ticks", out var current);
            entity.SetData("ticks", current + 1);
        }
    }

    private sealed class PingCommandHandler : IConsoleCommandHandler
    {
        public string Name => "ping";
        public string HelpText => "Responds with PONG";
        public int MinPositionalArgs => 0;
        public int MaxPositionalArgs => 1;

        public bool TryExecute(CommandInvocation invocation, IConsoleOutputChannel outputChannel, out string? errorMessage)
        {
            var payload = invocation.PositionalArgs.Count > 0 ? invocation.PositionalArgs[0] : string.Empty;
            outputChannel.Publish($"PONG:{payload}");
            errorMessage = null;
            return true;
        }
    }
}
