using System;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Save.Meta;
using Origo.Core.Snd.Metadata;
using Xunit;

namespace Origo.Core.Tests;

// ── SavePathLayout ─────────────────────────────────────────────────────

public class SaveMetaBuildContextTests
{
    [Fact]
    public void SaveMetaBuildContext_ExposesReadOnlyBlackboardViews()
    {
        var progress = new Blackboard.Blackboard();
        var session = new Blackboard.Blackboard();
        progress.SetValue("progress_key", 1);
        session.SetValue("session_key", "value");
        var host = new TestSndSceneHost();
        var ctx = new SaveMetaBuildContext("s1", "lvl1", progress, session, host);

        Assert.Equal("s1", ctx.SaveId);
        Assert.Equal("lvl1", ctx.CurrentLevelId);
        Assert.NotNull(ctx.SceneAccess);
        Assert.NotSame(host, ctx.SceneAccess);

        Assert.True(ctx.Progress.TryGet<int>("progress_key").found);
        Assert.True(ctx.Session.TryGet<string>("session_key").found);
        Assert.False(ctx.Progress is IBlackboard);
        Assert.False(ctx.Session is IBlackboard);
    }

    [Fact]
    public void SaveMetaBuildContext_SceneAccess_WrapsEntitiesAndNodesAsReadOnly()
    {
        var progress = new Blackboard.Blackboard();
        var session = new Blackboard.Blackboard();
        var host = new TestSndSceneHost();
        var meta = new SndMetaFluentBuilder("hero").Build();
        var created = host.CreateEntity(meta);
        created.SetData("hp", 42);
        created.SetTransient("scratch", 7);
        var ctx = new SaveMetaBuildContext("s1", "lvl1", progress, session, host);

        var hero = ctx.SceneAccess.FindByName("hero");
        Assert.NotNull(hero);
        Assert.Equal("hero", hero.Name);
        Assert.False(hero.IsPendingKill);
        Assert.True(hero.ContainsData("hp"));
        Assert.Equal(42, hero.GetData<int>("hp"));
        Assert.Equal((true, 42), hero.TryGetData<int>("hp"));
        Assert.Contains("hp", hero.GetDataKeys());
        Assert.Empty(hero.GetNodeNames());
        Assert.False(hero.HasStrategy("missing"));
        Assert.False(hero.HasActiveStrategy("missing"));
        Assert.False(hero.HasObserverStrategy(hero, "missing"));
        Assert.True(hero.TryGetTransient<int>("scratch", out var scratch));
        Assert.Equal(7, scratch);

        Assert.Throws<InvalidOperationException>(() => hero.SetData("hp", 99));
        Assert.Throws<InvalidOperationException>(() => hero.RemoveData("hp"));
        Assert.Throws<InvalidOperationException>(() => hero.AddStrategy("s"));
        Assert.Throws<InvalidOperationException>(() => hero.RemoveStrategy("s"));
        Assert.Throws<InvalidOperationException>(() => hero.AddActiveStrategy("a"));
        Assert.Throws<InvalidOperationException>(() => hero.RemoveActiveStrategy("a"));
        Assert.Throws<InvalidOperationException>(() => hero.InvokeStrategy("a"));
        Assert.Throws<InvalidOperationException>(() => hero.SetTransient("scratch", 9));
        Assert.Throws<InvalidOperationException>(() => hero.RemoveTransient("scratch"));
        Assert.Throws<InvalidOperationException>(() => hero.MountObserverStrategy(hero, "o"));
        Assert.Throws<InvalidOperationException>(() => hero.UnmountObserverStrategy(hero, "o"));
        Assert.Throws<InvalidOperationException>(() => _ = hero.OwningSession);

        Assert.Single(ctx.SceneAccess.GetEntities());
        Assert.Single(ctx.SceneAccess.FindByData("hp", 42));
        Assert.Empty(ctx.SceneAccess.FindByStrategy("missing"));
        Assert.Null(ctx.SceneAccess.FindByName("absent"));
    }

    [Fact]
    public void SaveMetaBuildContext_ThrowsOnNullArgs()
    {
        var bb = new Blackboard.Blackboard();
        var host = new TestSndSceneHost();

        Assert.Throws<ArgumentNullException>(() => new SaveMetaBuildContext(null!, "l", bb, bb, host));
        Assert.Throws<ArgumentNullException>(() => new SaveMetaBuildContext("s", null!, bb, bb, host));
        Assert.Throws<ArgumentNullException>(() => new SaveMetaBuildContext("s", "l", null!, bb, host));
        Assert.Throws<ArgumentNullException>(() => new SaveMetaBuildContext("s", "l", bb, null!, host));
        Assert.Throws<ArgumentNullException>(() => new SaveMetaBuildContext("s", "l", bb, bb, null!));
    }
}

// ── SaveGamePayload ────────────────────────────────────────────────────
