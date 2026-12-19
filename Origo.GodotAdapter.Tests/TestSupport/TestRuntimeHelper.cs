using Origo.Core;
using Origo.Core.Blackboard;
using Origo.Core.DataSource;
using Origo.Core.Runtime;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.TestSupport;

namespace Origo.GodotAdapter.Tests;

internal static class TestRuntimeHelper
{
    public static (OrigoRuntime runtime, TestSndSceneHost sceneHost) CreateRuntime()
    {
        var logger = new TestLogger();
        var sceneHost = new TestSndSceneHost();
        var tm = new TypeStringMapping();
        var registry = DataSourceFactory.CreateDefaultRegistry(tm);
        var io = DataSourceFactory.CreateDefaultIoGateway(new MemoryFileSystem());
        var bb = new Blackboard();

        var runtime = new OrigoRuntime(
            new OrigoMeta("Origo", "test", string.Empty),
            logger,
            sceneHost,
            tm,
            registry,
            io,
            bb);

        return (runtime, sceneHost);
    }

    public static void BootstrapForegroundSession(OrigoRuntime runtime)
    {
        var fs = new MemoryFileSystem();
        fs.WriteAllText("entry.json",
            "{ \"levels\": { \"main_menu\": { \"snd_scene\": \"res://levels/main_menu.json\" } }, \"main_menu_level\": \"main_menu\" }", true);
        fs.WriteAllText("res://levels/main_menu.json", "[]", true);
        var io = DataSourceFactory.CreateDefaultIoGateway(fs);
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);

        var ctx = new SndContext(new SndContextParameters(
            runtime, io, metaAccess, pathResolver, "root", "initial", "entry.json"));
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();
    }
}
