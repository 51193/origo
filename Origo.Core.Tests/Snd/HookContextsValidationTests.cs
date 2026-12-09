using System;
using Origo.Core.Snd;
using Origo.Core.Snd.Scene;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Bound-time validation for the three-view carrier: a partial
///     <see cref="SndHookContexts" /> must fail at the bind/creation boundary
///     instead of when the first entity hook needs the missing view.
/// </summary>
public class HookContextsValidationTests
{
    [Fact]
    public void Validate_NullStrategy_Throws()
    {
        var contexts = new SndHookContexts(
            null!, NullSndContext.Instance, NullSndContext.Instance);

        Assert.Throws<ArgumentNullException>(contexts.Validate);
    }

    [Fact]
    public void Validate_NullBeforeSave_Throws()
    {
        var contexts = new SndHookContexts(
            NullSndContext.Instance, null!, NullSndContext.Instance);

        Assert.Throws<ArgumentNullException>(contexts.Validate);
    }

    [Fact]
    public void Validate_NullBeforeQuit_Throws()
    {
        var contexts = new SndHookContexts(
            NullSndContext.Instance, NullSndContext.Instance, null!);

        Assert.Throws<ArgumentNullException>(contexts.Validate);
    }

    [Fact]
    public void FullMemorySceneHost_BindContext_NullBeforeSave_Throws()
    {
        var host = new FullMemorySndSceneHost(new TestLogger());
        var incomplete = new SndHookContexts(
            NullSndContext.Instance, null!, NullSndContext.Instance);

        Assert.Throws<ArgumentNullException>(() =>
            host.BindContext(NullSndContext.Instance, incomplete));
    }

    [Fact]
    public void FullMemorySceneHost_BindContext_NullBeforeQuit_Throws()
    {
        var host = new FullMemorySndSceneHost(new TestLogger());
        var incomplete = new SndHookContexts(
            NullSndContext.Instance, NullSndContext.Instance, null!);

        Assert.Throws<ArgumentNullException>(() =>
            host.BindContext(NullSndContext.Instance, incomplete));
    }
}
