using System;
using System.Collections.Generic;
using System.IO;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.DataSource;
using Origo.Core.DataSource.Codec;
using Origo.Core.Logging;
using Origo.Core.Save;
using Origo.Core.Save.Storage;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Origo.Core.Snd.Strategy;
using Origo.Core.StateMachine;
using Xunit;

namespace Origo.Core.Tests;

public class PersistenceHardeningTests
{
    private const string _quitProbeIndex = "test.persist.quit_probe";
    private const string _beforeSaveFlushIndex = "test.persist.before_save_flush";
    private const string _beforeSaveWriteExtraIndex = "test.persist.before_save_write_extra";
    private const string _beforeSaveBoomIndex = "test.persist.before_save_boom";

    // ── TypedDataConverter strictness ──

    [Fact]
    public void TypedDataConverter_MissingDataProperty_Throws()
    {
        var registry = TestFactory.CreateRegistry();
        var node = TestFactory.NodeFromJson("""{"type":"String"}""");

        var ex = Assert.Throws<InvalidOperationException>(() => registry.Read<TypedData>(node));
        Assert.Contains("missing the required 'data'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypedDataConverter_NullDataForUnregisteredValueTypeDecimal_Throws()
    {
        var registry = TestFactory.CreateRegistry();
        var node = TestFactory.NodeFromJson("""{"type":"Decimal","data":null}""");

        var ex = Assert.Throws<InvalidOperationException>(() => registry.Read<TypedData>(node));
        Assert.Contains("value type", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TypedDataConverter_NullDataForUnregisteredReferenceTypeArray_Throws()
    {
        var registry = TestFactory.CreateRegistry();
        var node = TestFactory.NodeFromJson($$"""{"type":"{{BclTypeNames.ArrayInt32}}","data":null}""");

        var ex = Assert.Throws<InvalidOperationException>(() => registry.Read<TypedData>(node));
        Assert.Contains("unregistered", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TypedDataConverter_NonMapNode_Throws()
    {
        var registry = TestFactory.CreateRegistry();
        var node = TestFactory.NodeFromJson("""[1,2]""");

        Assert.Throws<InvalidOperationException>(() => registry.Read<TypedData>(node));
    }

    // ── .payload.sha invalidation & idempotency ──

    [Fact]
    public void PartialCheckpoints_DeleteStaleCurrentPayloadSha()
    {
        var fs = new MemoryFileSystem();
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var io = DataSourceFactory.CreateDefaultIoGateway(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var storage = new DefaultSaveStorageService(metaAccess, io, pathResolver, "root");
        var logger = new TestLogger();

        storage.WriteSavePayloadToCurrentThenSnapshot(
            TestFactory.CreateMinimalPayload("001", "default"), "001", logger);
        Assert.True(fs.Exists("root/current/.payload.sha"));

        storage.WriteProgressOnlyToCurrent(
            TestFactory.NodeFromJson("""{"origo.session_topology":{"type":"String","data":"__foreground__=default=false"}}"""),
            TestFactory.NodeFromJson("""{"machines":[]}"""));
        Assert.False(fs.Exists("root/current/.payload.sha"));

        storage.WriteSavePayloadToCurrentThenSnapshot(
            TestFactory.CreateMinimalPayload("001", "default"), "001", logger);
        Assert.True(fs.Exists("root/current/.payload.sha"));

        storage.WriteLevelPayloadOnlyToCurrent(new LevelPayload
        {
            LevelId = "default",
            SndSceneNode = TestFactory.NodeFromJson("[]"),
            SessionNode = TestFactory.NodeFromJson("{}"),
            SessionStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}""")
        });
        Assert.False(fs.Exists("root/current/.payload.sha"));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_InvalidPayload_ThrowsEvenWhenShaMatches()
    {
        var fs = new MemoryFileSystem();
        var metaAccess = DataSourceFactory.CreateFileMetaAccess(fs);
        var io = DataSourceFactory.CreateDefaultIoGateway(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var handle = new SaveFileHandle(metaAccess, io, pathResolver, "root");
        var logger = new TestLogger();

        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(
            handle, TestFactory.CreateMinimalPayload("001", "default"), "001", logger);

        var broken = TestFactory.CreateMinimalPayload("001", "default");
        broken.ActiveLevelId = "missing_level";

        Assert.Throws<InvalidOperationException>(() =>
            SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, broken, "001", logger));
    }

    [Fact]
    public void ComputePayloadHash_DifferentActiveLevelId_DifferentHash()
    {
        var a = TestFactory.CreateMinimalPayload("001", "level_a");
        a.Levels["level_b"] = new LevelPayload
        {
            LevelId = "level_b",
            SndSceneNode = TestFactory.NodeFromJson("[]"),
            SessionNode = TestFactory.NodeFromJson("{}"),
            SessionStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}""")
        };

        var b = TestFactory.CreateMinimalPayload("001", "level_a");
        b.Levels["level_b"] = new LevelPayload
        {
            LevelId = "level_b",
            SndSceneNode = TestFactory.NodeFromJson("[]"),
            SessionNode = TestFactory.NodeFromJson("{}"),
            SessionStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}""")
        };
        b.ActiveLevelId = "level_b";

        Assert.NotEqual(SavePayloadWriter.ComputePayloadHash(a), SavePayloadWriter.ComputePayloadHash(b));
    }

    // ── Pre-load validation before destroying active ProgressRun ──

    [Fact]
    public void LoadGame_InvalidOrFutureVersionSave_PreservesActiveRunAndCurrentDirectory()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new QuitProbeStrategy())
            .Build();
        harness.SpawnEntity("Hero", [_quitProbeIndex]);
        harness.Context.StateFacet.ProgressBlackboard!.SetValue("progress_marker", 42);
        harness.Context.Save.RequestSaveGame("good_slot");
        harness.Context.FlushFrame();

        // Seed a future-version save with a v99 unknown type in progress.json
        // and a UTF-8 BOM on meta.map to verify BOTH BOM stripping and
        // version-before-progress ordering.
        harness.FileSystem.SeedFile("root/save_future_slot/meta.map", "\uFEFForigo.format_version: 99\n");
        harness.FileSystem.SeedFile("root/save_future_slot/progress.json",
            """{"future_key":{"type":"FutureUnknownType","data":123}}""");
        harness.FileSystem.SeedFile("root/save_future_slot/progress_state_machines.json", """{"machines":[]}""");

        harness.Context.Save.RequestLoadGame("future_slot");
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("format version 99", ex.Message, StringComparison.Ordinal);

        // Active run, entity, progress blackboard, and current/ must remain intact.
        Assert.False(harness.Context.StateFacet.SystemBlackboard.ContainsKey("quit_probe_fired"));
        Assert.NotNull(harness.Context.Runtime.SessionManager.ForegroundSession);
        Assert.NotNull(harness.GameSession.FindByName("Hero"));
        var (found, marker) = harness.Context.StateFacet.ProgressBlackboard!.TryGet<int>("progress_marker");
        Assert.True(found);
        Assert.Equal(42, marker);
        Assert.True(harness.FileSystem.DirectoryExists("root/current"));

        // Loading a missing save also leaves the active run completely untouched.
        harness.Context.Save.RequestLoadGame("does_not_exist");
        Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.False(harness.Context.StateFacet.SystemBlackboard.ContainsKey("quit_probe_fired"));
        Assert.NotNull(harness.GameSession.FindByName("Hero"));
    }

    [Fact]
    public void LoadMainMenuEntry_CorruptEntryConfig_PreservesActiveRun()
    {
        var harness = GameplaySimulationHarness.Create().Build();
        harness.SpawnEntity("ActiveHero", []);
        harness.FileSystem.WriteAllText("entry.json", "{ broken json", overwrite: true);

        harness.Context.Lifecycle.RequestLoadMainMenuEntrySave();
        Assert.ThrowsAny<Exception>(() => harness.Context.FlushFrame());

        Assert.NotNull(harness.Context.Runtime.SessionManager.ForegroundSession);
        Assert.NotNull(harness.GameSession.FindByName("ActiveHero"));
    }

    // ── SaveMetaMerger after BeforeSave & extra/ rollback transaction ──

    [Fact]
    public void SaveGame_MetaContributors_ObserveStateFlushedDuringBeforeSave()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new BeforeSaveFlushStrategy())
            .Build();
        harness.SpawnEntity("Flusher", [_beforeSaveFlushIndex]);

        ((ISndContext)harness.Context).Persistence.Save.RegisterSaveMetaContributor(ctx =>
        {
            var (found, flushed) = ctx.Progress!.TryGet<string>("flushed_in_before_save");
            return new Dictionary<string, string>
            {
                ["flushed"] = found ? flushed! : "missing"
            };
        });

        harness.Context.Save.RequestSaveGame("meta_after_hook");
        harness.Context.FlushFrame();

        var entries = ((ISndContext)harness.Context).Persistence.Save.ListSavesWithMetaData();
        var entry = Assert.Single(entries, e => e.SaveId == "meta_after_hook");
        Assert.Equal("yes", entry.MetaData["flushed"]);
    }

    [Fact]
    public void SaveGame_WhenLaterBeforeSaveThrows_RollsBackExtraDirectoryChanges()
    {
        var harness = GameplaySimulationHarness.Create()
            .WithStrategy(() => new BeforeSaveWriteExtraStrategy())
            .WithStrategy(() => new BeforeSaveBoomStrategy())
            .Build();
        ((ISndContext)harness.Context).Persistence.ArchiveFileAccess.WriteFile(
            "existing.json", DataSourceNode.CreateObject().Add("v", DataSourceNode.CreateNumber(1)));

        harness.SpawnEntity("A_Writer", [_beforeSaveWriteExtraIndex]);
        harness.SpawnEntity("B_Boom", [_beforeSaveBoomIndex]);

        harness.Context.Save.RequestSaveGame("tx_fail");
        var ex = Assert.Throws<InvalidOperationException>(() => harness.Context.FlushFrame());
        Assert.Contains("BEFORE_SAVE_BOOM", ex.Message, StringComparison.Ordinal);

        // existing.json must be restored to v=1 and partial.json must be rolled back.
        Assert.False(harness.FileSystem.Exists("root/current/extra/partial.json"));
        Assert.True(harness.FileSystem.Exists("root/current/extra/existing.json"));
        using var restored = ((ISndContext)harness.Context).Persistence.ArchiveFileAccess.ReadFile("existing.json");
        Assert.Equal(1, restored["v"].As<int>());
        Assert.False(harness.FileSystem.DirectoryExists("root/.extra_save_tx_bak"));
    }

    [Fact]
    public void SaveGame_WhenSystemBlackboardWriteFailsAfterSnapshotCommit_DoesNotRollBackCommittedExtraFiles()
    {
        var innerFs = new MemoryFileSystem();
        var failSystemJson = false;
        var fs = new FailOnWriteFileSystem(innerFs, path => failSystemJson && path.Contains("system.json", StringComparison.Ordinal));
        innerFs.SeedFile("entry.json",
            """{ "levels": { "main_menu": { "snd_scene": "res://levels/main_menu.json" } }, "main_menu_level": "main_menu" }""");
        innerFs.SeedFile("res://levels/main_menu.json", "[]");

        using var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Persist", "0.2.0", "Test"),
            FileSystem = fs,
            Logger = Origo.Core.Logging.NullLogger.Instance,
            SaveRootPath = "root",
            InitialSaveRootPath = "res://initial",
            EntryConfigPath = "entry.json",
            AutoDiscoverStrategies = false
        });
        host.Runtime.SndWorld.RegisterStrategy(() => new BeforeSaveWriteExtraStrategy());
        host.Bootstrap();
        host.DriveFrame(0.016);

        host.Context.Persistence.ArchiveFileAccess.WriteFile(
            "existing.json", DataSourceNode.CreateObject().Add("v", DataSourceNode.CreateNumber(1)));
        host.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("Writer").AddLifecycleStrategy(_beforeSaveWriteExtraIndex).Build());

        // Inject an I/O failure on system.json write (which happens in SetActiveSaveSlot
        // AFTER WriteSavePayloadToCurrentThenSnapshot has already committed the snapshot).
        failSystemJson = true;

        host.Context.Persistence.Save.RequestSaveGame("post_commit_sys_fail");
        Assert.Throws<IOException>(() => host.DriveFrame(0.016));
        failSystemJson = false;

        // Snapshot committed AND current/extra/ must match the snapshot (v=999, partial.json present)
        // rather than rolling back current/extra/ to stale pre-save state.
        Assert.True(innerFs.Exists("root/save_post_commit_sys_fail/extra/partial.json"));
        Assert.True(innerFs.Exists("root/current/extra/partial.json"));
        using var currentExtra = host.Context.Persistence.ArchiveFileAccess.ReadFile("existing.json");
        Assert.Equal(999, currentExtra["v"].As<int>());
        Assert.False(innerFs.DirectoryExists("root/.extra_save_tx_bak"));
    }

    [Fact]
    public void ArchiveFileAccess_CreatesParentDirectoriesExplicitlyAndRejectsInvalidPaths()
    {
        var inner = new MemoryFileSystem();
        var strictFs = new RequireParentDirectoryFileSystem(inner);
        var io = TestFactory.CreateIoGateway(strictFs);
        var meta = TestFactory.CreateFileMetaAccess(strictFs);
        var pathResolver = TestFactory.CreatePathResolver(strictFs);
        var registry = TestFactory.CreateRegistry();
        var archive = new SndContextArchiveFileAccess(
            io, meta, registry, pathResolver, "root", new DefaultSavePathPolicy());

        archive.WriteFile("nested/sub/item.json", DataSourceNode.CreateObject().Add("ok", DataSourceNode.CreateBoolean(true)), overwrite: true);
        archive.WriteObject("other/deep/num.json", 7, overwrite: true);

        Assert.True(strictFs.DirectoryExists("root/current/extra/nested/sub"));
        Assert.True(strictFs.DirectoryExists("root/current/extra/other/deep"));
        Assert.Equal(7, archive.ReadObject<int>("other/deep/num.json"));

        Assert.Throws<ArgumentException>(() => archive.ReadFile("/abs.json"));
        Assert.Throws<ArgumentException>(() => archive.ReadFile("user://escape.json"));
        Assert.Throws<ArgumentException>(() => archive.ReadFile("C:/escape.json"));
        Assert.Throws<ArgumentException>(() => archive.ReadFile("./dot.json"));
        Assert.Throws<ArgumentException>(() => archive.ReadFile("a//b.json"));
        Assert.Throws<ArgumentException>(() => archive.ReadFile("dir/"));
        Assert.Throws<ArgumentException>(() => archive.ReadFile("bad\0.json"));
    }

    [Fact]
    public void RestoreExtraFilesFromSnapshot_ClearsStaleDestinationExtraFiles()
    {
        var fs = new MemoryFileSystem();
        var meta = DataSourceFactory.CreateFileMetaAccess(fs);
        var io = DataSourceFactory.CreateDefaultIoGateway(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var storage = new DefaultSaveStorageService(meta, io, pathResolver, "root");

        fs.SeedFile("root/current/extra/stale.json", """{"old":true}""");
        fs.SeedFile("root/save_001/extra/fresh.json", """{"new":true}""");

        storage.RestoreExtraFilesFromSnapshot("001");

        Assert.False(fs.Exists("root/current/extra/stale.json"));
        Assert.True(fs.Exists("root/current/extra/fresh.json"));

        // Snapshot with NO extra/ directory must still clear current/extra/.
        fs.CreateDirectory("root/save_002");
        storage.RestoreExtraFilesFromSnapshot("002");
        Assert.False(fs.DirectoryExists("root/current/extra"));
    }

    // ── Codecs, BOM, line numbers, strict null handling, PersistentBlackboard ──

    [Fact]
    public void Codecs_StripUtf8Bom_AndEmitDeterministicLfLineEndings()
    {
        var jsonCodec = new JsonDataSourceCodec();
        using var jsonNode = jsonCodec.Decode("\uFEFF{\"x\":1}");
        Assert.Equal(1, jsonNode["x"].As<int>());

        var mapCodec = new MapDataSourceCodec();
        using var mapNode = mapCodec.Decode("\uFEFForigo.format_version: 2\nname: hero\n");
        Assert.Equal("2", mapNode["origo.format_version"].AsString());
        Assert.Equal("hero", mapNode["name"].AsString());

        var encoded = mapCodec.Encode(mapNode);
        Assert.DoesNotContain("\r", encoded, StringComparison.Ordinal);
        Assert.Equal("name: hero\norigo.format_version: 2\n", encoded);
    }

    [Fact]
    public void KeyValueFileParser_ReportsOneBasedLineNumberOnError()
    {
        var ex = Assert.Throws<FormatException>(() =>
            KeyValueFileParser.Parse("# comment\n\nvalid: ok\nbroken_line", "test.map", new TestLogger()));
        Assert.Contains("line 4", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Converters_RejectExplicitNullForCollectionAndMapFields()
    {
        var registry = TestFactory.CreateRegistry();

        Assert.Throws<InvalidOperationException>(() =>
            registry.Read<StateMachineContainerPayload>(
                TestFactory.NodeFromJson("""{"machines":[{"key":"m","pushIndex":"p","popIndex":"q","stack":null}]}""")));
        Assert.Throws<InvalidOperationException>(() =>
            registry.Read<StrategyMetaData>(TestFactory.NodeFromJson("""{"lifecycle_indices":null}""")));
        Assert.Throws<InvalidOperationException>(() =>
            registry.Read<StrategyMetaData>(TestFactory.NodeFromJson("""{"active_indices":null}""")));
        Assert.Throws<InvalidOperationException>(() =>
            registry.Read<StrategyMetaData>(TestFactory.NodeFromJson("""{"observer_indices":null}""")));
        Assert.Throws<InvalidOperationException>(() =>
            registry.Read<StrategyMetaData>(TestFactory.NodeFromJson("""{"observer_indices":[{"Target":null}]}""")));
        Assert.Throws<InvalidOperationException>(() =>
            registry.Read<DataMetaData>(TestFactory.NodeFromJson("""{"pairs":null}""")));
        Assert.Throws<InvalidOperationException>(() =>
            registry.Read<NodeMetaData>(TestFactory.NodeFromJson("""{"pairs":null}""")));
    }

    [Fact]
    public void DataSourceIoOptions_DoesNotTrimWhitespaceSuffixes()
    {
        var options = new DataSourceIoOptions();
        options.RegisterSuffix(".json", DataSourceCodecKind.Json);

        Assert.Throws<ArgumentException>(() => options.RegisterSuffix(" .map ", DataSourceCodecKind.Map));
        Assert.False(options.TryResolveCodecKind("file.json ", out _, out _));
        Assert.True(options.TryResolveCodecKind("file.json", out var kind, out _));
        Assert.Equal(DataSourceCodecKind.Json, kind);
    }

    [Fact]
    public void PersistentBlackboard_FailedSerializationRollsBackInMemoryState_AndCleansStaleBackup()
    {
        var fs = new MemoryFileSystem();
        var meta = DataSourceFactory.CreateFileMetaAccess(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var io = TestFactory.CreateIoGateway(fs);
        var registry = TestFactory.CreateRegistry();
        const string path = "user://origo/system.json";

        var board = new PersistentBlackboard(meta, pathResolver, path, io, registry, new Blackboard.Blackboard());
        board.SetValue("good", 1);

        // Unregistered custom type fails during Persist; in-memory state must roll back
        // so subsequent valid writes are not permanently poisoned.
        Assert.ThrowsAny<Exception>(() => board.SetValue("bad", new UnregisteredPayload()));
        Assert.False(board.ContainsKey("bad"));

        board.SetValue("good", 2);
        var (found, val) = board.TryGet<int>("good");
        Assert.True(found);
        Assert.Equal(2, val);

        // Stale .bak.json alongside existing primary is cleaned on LoadFromDisk.
        fs.SeedFile(path + ".bak.json", "{}");
        var reloaded = new PersistentBlackboard(meta, pathResolver, path, io, registry, new Blackboard.Blackboard());
        reloaded.LoadFromDisk();
        Assert.False(fs.Exists(path + ".bak.json"));
    }

    [Fact]
    public void SaveFileHandleAndPathLayout_PathBoundaries_AreStrictAndConsistent()
    {
        // Literal filenames containing '..' are not traversal segments.
        Assert.Null(Record.Exception(() => SaveFileHandle.RejectPathTraversal("foo../bar.json")));
        Assert.Null(Record.Exception(() => SaveFileHandle.RejectPathTraversal("notes..")));
        Assert.Throws<ArgumentException>(() => SaveFileHandle.RejectPathTraversal("foo/../bar.json"));

        // StripPathPrefix fails fast on mismatch and handles Windows drive casing.
        Assert.Equal("sub/file.json", SavePathLayout.StripPathPrefix(@"C:\Saves\sub\file.json", @"c:/saves"));
        Assert.Throws<InvalidOperationException>(() =>
            SavePathLayout.StripPathPrefix("other/file.json", "current"));
    }

    [Fact]
    public void SnapshotCopy_SkipsUnmigratedLegacyLevelAndOsMetadataFiles()
    {
        var fs = new MemoryFileSystem();
        var meta = DataSourceFactory.CreateFileMetaAccess(fs);
        var io = DataSourceFactory.CreateDefaultIoGateway(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var handle = new SaveFileHandle(meta, io, pathResolver, "root");
        var logger = new TestLogger();

        fs.SeedFile("root/current/level_Legacy/snd_scene.json", "[]");
        fs.SeedFile("root/current/extra/.DS_Store", "binary-junk");
        fs.SeedFile("root/current/extra/Thumbs.db", "binary-junk");
        fs.SeedFile("root/current/extra/data.json", """{"ok":true}""");

        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(
            handle, TestFactory.CreateMinimalPayload("001", "default"), "001", logger);

        // Legacy level stays in current/ for migration, but is NOT copied into save_001.
        Assert.True(fs.Exists("root/current/level_Legacy/snd_scene.json"));
        Assert.False(fs.Exists("root/save_001/level_Legacy/snd_scene.json"));
        Assert.False(fs.Exists("root/save_001/extra/.DS_Store"));
        Assert.False(fs.Exists("root/save_001/extra/Thumbs.db"));
        Assert.True(fs.Exists("root/save_001/extra/data.json"));

        // The new snapshot must be cleanly readable.
        var readBack = SaveStorageFacade.ReadSavePayloadFromSnapshot(handle, "001", "default");
        SavePayloadDisposal.Dispose(readBack);
    }

    [Fact]
    public void CaseVariantIncompleteBackup_DoesNotShadowCanonicalCompleteBackup_AndDeleteRemovesOnlySameCaseIdVariants()
    {
        var fs = new MemoryFileSystem();
        var meta = DataSourceFactory.CreateFileMetaAccess(fs);
        var io = DataSourceFactory.CreateDefaultIoGateway(fs);
        var pathResolver = DataSourceFactory.CreatePathResolver(fs);
        var handle = new SaveFileHandle(meta, io, pathResolver, "root");

        // Seed an incomplete uppercase .BAK alongside a complete canonical .bak.
        fs.CreateDirectory("root/save_slot.BAK");
        fs.SeedFile("root/save_slot.bak/progress.json",
            """{"origo.session_topology":{"type":"String","data":"__foreground__=default=false"}}""");
        fs.SeedFile("root/save_slot.bak/progress_state_machines.json", """{"machines":[]}""");
        fs.SeedFile("root/save_slot.bak/level_default/snd_scene.json", "[]");
        fs.SeedFile("root/save_slot.bak/level_default/session.json", "{}");
        fs.SeedFile("root/save_slot.bak/level_default/session_state_machines.json", """{"machines":[]}""");

        var ids = SaveStorageFacade.EnumerateSaveIds(handle);
        Assert.Contains("slot", ids);
        Assert.True(fs.DirectoryExists("root/save_slot"));

        // Seed additional case-variant backup/temp remnants plus an unrelated differently-cased save ID.
        fs.CreateDirectory("root/save_slot.Bak");
        fs.CreateDirectory("root/save_slot.TMP");
        fs.CreateDirectory("root/save_SLOT.bak");
        SaveStorageFacade.DeleteSave(handle, "slot");

        Assert.False(fs.DirectoryExists("root/save_slot"));
        Assert.False(fs.DirectoryExists("root/save_slot.BAK"));
        Assert.False(fs.DirectoryExists("root/save_slot.Bak"));
        Assert.False(fs.DirectoryExists("root/save_slot.TMP"));
        // Differently-cased save ID prefix must NOT be touched by deleting "slot".
        Assert.True(fs.DirectoryExists("root/save_SLOT.bak"));
    }

    [Fact]
    public void RequestSaveGame_ExtraBackupBeginFailure_DoesNotDeadlockContext()
    {
        var inner = new MemoryFileSystem();
        var failCopyOnce = true;
        var fs = new CustomHookFileSystem(inner, onCopy: (_, dst) =>
        {
            if (failCopyOnce && dst.Contains(".extra_save_tx_bak", StringComparison.Ordinal))
            {
                failCopyOnce = false;
                throw new IOException("simulated extra backup copy failure");
            }
        });
        var (ctx, _) = CreateContext(fs);
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        ctx.ArchiveFileAccess.WriteFile("note.json", DataSourceNode.CreateObject().Add("v", DataSourceNode.CreateNumber(1)));
        ctx.Save.RequestSaveGame("slot_fail_begin");
        var ex = Assert.Throws<IOException>(() => ctx.FlushFrame());
        Assert.Contains("simulated extra backup copy failure", ex.Message, StringComparison.Ordinal);

        // Context must NOT be deadlocked in Workflow phase and partial backup must be cleaned up.
        Assert.True(((ISndContext)ctx).Runtime.IsPersistenceIdle);
        Assert.False(inner.DirectoryExists("root/.extra_save_tx_bak"));

        // A subsequent save must succeed cleanly.
        ctx.Save.RequestSaveGame("slot_after_begin_fail");
        ctx.FlushFrame();
        Assert.Contains("slot_after_begin_fail", ctx.Save.ListSaves());
    }

    [Fact]
    public void RequestSaveGame_BackupCleanupFailureAfterCommit_PreservesCommittedExtraDirectory()
    {
        var inner = new MemoryFileSystem();
        var failCommitDelete = false;
        var fs = new CustomHookFileSystem(inner, onDeleteDirectory: dir =>
        {
            if (failCommitDelete && dir.Contains(".extra_save_tx_bak", StringComparison.Ordinal))
                throw new IOException("transient backup dir lock");
        });
        var (ctx, _) = CreateContext(fs);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new BeforeSaveWriteExtraStrategy());
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        ctx.ArchiveFileAccess.WriteFile("existing.json", DataSourceNode.CreateObject().Add("v", DataSourceNode.CreateNumber(1)));
        ctx.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("writer").AddLifecycleStrategy(_beforeSaveWriteExtraIndex).Build());

        failCommitDelete = true;
        ctx.Save.RequestSaveGame("slot_committed");
        ctx.FlushFrame();

        // Snapshot committed: current/extra/ must retain the newly written v=999, NOT be rolled back to v=1.
        using var updated = ctx.ArchiveFileAccess.ReadFile("existing.json");
        Assert.Equal(999, updated["v"].As<int>());
        Assert.True(ctx.ArchiveFileAccess.FileExists("partial.json"));
    }

    [Fact]
    public void SaveAndLoadCompleted_FireAfterIdleDecrement_AllowDeleteSave_DistinguishMainMenu_AndIsolateSubscribers()
    {
        var fs = new MemoryFileSystem();
        var (ctx, _) = CreateContext(fs);
        var shell = (ISndContext)ctx;

        var loadedEvents = new List<(string SaveId, bool Idle, int Pending)>();
        var savedEvents = new List<(string SaveId, bool Idle, int Pending)>();

        shell.Persistence.Save.LoadCompleted += id =>
            loadedEvents.Add((id, shell.Runtime.IsPersistenceIdle, shell.Runtime.GetPendingPersistenceRequestCount()));
        shell.Persistence.Save.SaveCompleted += id =>
            savedEvents.Add((id, shell.Runtime.IsPersistenceIdle, shell.Runtime.GetPendingPersistenceRequestCount()));

        // Main-menu entry emits empty string (not "000") and observes IsPersistenceIdle == true.
        shell.Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();
        var (menuSaveId, menuIdle, menuPending) = Assert.Single(loadedEvents);
        Assert.Equal(string.Empty, menuSaveId);
        Assert.True(menuIdle);
        Assert.Equal(0, menuPending);

        // Save slot_1, then save slot_2 and delete slot_1 INSIDE SaveCompleted handler.
        shell.Persistence.Save.RequestSaveGame("slot_1");
        ctx.FlushFrame();
        Assert.Single(savedEvents);
        Assert.True(savedEvents[0].Idle);

        var deletedInHandler = false;
        void RotateOldSlot(string id)
        {
            if (id == "slot_2")
            {
                shell.Persistence.Save.DeleteSave("slot_1");
                deletedInHandler = true;
            }
        }
        shell.Persistence.Save.SaveCompleted += RotateOldSlot;
        shell.Persistence.Save.RequestSaveGame("slot_2");
        ctx.FlushFrame();
        shell.Persistence.Save.SaveCompleted -= RotateOldSlot;
        Assert.True(deletedInHandler);
        Assert.DoesNotContain("slot_1", shell.Persistence.Save.ListSaves());

        // Subscriber #1 throwing does NOT skip subscriber #2 (and propagates the failure).
        var secondRan = false;
        void ThrowSub(string _) => throw new InvalidOperationException("save_sub1_boom");
        void OkSub(string _) => secondRan = true;
        shell.Persistence.Save.SaveCompleted += ThrowSub;
        shell.Persistence.Save.SaveCompleted += OkSub;
        try
        {
            shell.Persistence.Save.RequestSaveGame("slot_3");
            var ex = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
            Assert.Contains("save_sub1_boom", ex.Message, StringComparison.Ordinal);
            Assert.True(secondRan);
        }
        finally
        {
            shell.Persistence.Save.SaveCompleted -= ThrowSub;
            shell.Persistence.Save.SaveCompleted -= OkSub;
        }
    }

    [Fact]
    public void LoadGame_EntityWithNullRegisteredReferenceData_FailsPreValidationWithoutDestroyingLiveRun()
    {
        var fs = new MemoryFileSystem();
        var (ctx, _) = CreateContext(fs);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new QuitProbeStrategy());
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        var fg = ctx.Runtime.SessionManager.ForegroundSession!;
        fg.Spawn(new SndMetaFluentBuilder("live_hero").AddLifecycleStrategy(_quitProbeIndex).Build());
        ctx.Save.RequestSaveGame("corrupt_entity_data");
        ctx.FlushFrame();

        // Inject a registered reference type with null data into the saved entity's data map.
        fs.SeedFile("root/save_corrupt_entity_data/level_main_menu/snd_scene.json",
            """[{"name":"bad","node":{"pairs":{}},"strategy":{"lifecycle_indices":[],"active_indices":[]},"data":{"pairs":{"title":{"type":"String","data":null}}}}]""");

        ctx.Save.RequestLoadGame("corrupt_entity_data");
        var ex = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
        Assert.Contains("null value", ex.Message, StringComparison.OrdinalIgnoreCase);

        // Live ProgressRun and current/ must remain completely untouched.
        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession!.FindByName("live_hero"));
        Assert.False(ctx.StateFacet.SystemBlackboard.ContainsKey("quit_probe_fired"));
        Assert.True(fs.DirectoryExists("root/current"));
    }

    [Fact]
    public void JsonDataSourceCodec_RejectsDuplicateObjectKeysFailFast()
    {
        var codec = new JsonDataSourceCodec();
        using var node = codec.Decode("""{"a":1,"a":2}""");
        var ex = Assert.Throws<FormatException>(() => _ = node.Keys);
        Assert.Contains("duplicate property 'a'", ex.Message, StringComparison.Ordinal);
    }

    // ── Test helpers ──

    private static (SndContext Context, FullMemorySndSceneHost Host) CreateContext(IFileSystem fs)
    {
        fs.WriteAllText(
            "entry.json",
            """{"main_menu_level":"main_menu","levels":{"main_menu":{"snd_scene":"main_menu.json"}}}""",
            overwrite: true);
        fs.WriteAllText("main_menu.json", "[]", overwrite: true);

        var host = new FullMemorySndSceneHost(NullLogger.Instance);
        var runtime = TestFactory.CreateRuntime(
            NullLogger.Instance,
            host,
            new TypeStringMapping(),
            new Blackboard.Blackboard(),
            fs);
        host.BindWorld(runtime.SndWorld);
        var ctx = new SndContext(new SndContextParameters(
            runtime,
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreateFileMetaAccess(fs),
            TestFactory.CreatePathResolver(fs),
            "root",
            "initial",
            "entry.json")
        {
            AutoDiscoverStrategies = false
        });
        return (ctx, host);
    }

    [Fact]
    public void ExtraDirectoryTransaction_WhenRollbackRenameFails_PreservesBackupDirectory()
    {
        var inner = new MemoryFileSystem();
        var failRollbackRename = false;
        var fs = new CustomHookFileSystem(inner, onRename: (src, dst) =>
        {
            if (failRollbackRename
                && src.Contains(".extra_save_tx_bak", StringComparison.Ordinal)
                && dst.EndsWith("/extra", StringComparison.Ordinal))
            {
                throw new IOException("simulated rollback rename lock");
            }
        });
        var (ctx, _) = CreateContext(fs);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new BeforeSaveWriteExtraStrategy());
        ctx.Runtime.SndWorld.RegisterStrategy(() => new BeforeSaveBoomStrategy());
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        ctx.ArchiveFileAccess.WriteFile("existing.json", DataSourceNode.CreateObject().Add("v", DataSourceNode.CreateNumber(1)));
        ctx.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("writer").AddLifecycleStrategy(_beforeSaveWriteExtraIndex).Build());
        ctx.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("boomer").AddLifecycleStrategy(_beforeSaveBoomIndex).Build());

        failRollbackRename = true;
        ctx.Save.RequestSaveGame("slot_rollback_fail");
        var ex = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
        Assert.Contains("BEFORE_SAVE_BOOM", ex.Message, StringComparison.Ordinal);

        // When rollback Rename fails, .extra_save_tx_bak is the ONLY intact pre-save copy
        // of current/extra/ and MUST be preserved rather than deleted in finally.
        Assert.True(inner.DirectoryExists("root/.extra_save_tx_bak"));
        Assert.True(inner.Exists("root/.extra_save_tx_bak/existing.json"));

        // When the transient lock clears and the user retries saving (without the throwing
        // strategy), ExtraDirectoryTransaction.Begin must restore the preserved backup
        // instead of deleting it and losing existing.json.
        failRollbackRename = false;
        ctx.Runtime.SessionManager.ForegroundSession!.RequestKillEntity("boomer");
        ctx.Runtime.SessionManager.ForegroundSession!.RequestKillEntity("writer");
        ctx.FlushFrame();

        ctx.Save.RequestSaveGame("slot_recovered_extra");
        ctx.FlushFrame();

        Assert.True(ctx.ArchiveFileAccess.FileExists("existing.json"));
        using var recovered = ctx.ArchiveFileAccess.ReadFile("existing.json");
        Assert.Equal(1, recovered["v"].As<int>());
        Assert.True(inner.Exists("root/save_slot_recovered_extra/extra/existing.json"));
    }

    [Fact]
    public void ExtraDirectoryTransaction_StaleWriteMarkerFromPriorFailure_DoesNotSkipPreWriteRollback()
    {
        var fs = new MemoryFileSystem();
        var (ctx, _) = CreateContext(fs);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new BeforeSaveWriteExtraStrategy());
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        ctx.ArchiveFileAccess.WriteFile("existing.json", DataSourceNode.CreateObject().Add("v", DataSourceNode.CreateNumber(1)));
        ctx.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("writer").AddLifecycleStrategy(_beforeSaveWriteExtraIndex).Build());

        // Simulate a stale .write_in_progress marker left by a prior failed snapshot,
        // and store an unpaired UTF-16 surrogate in ProgressBlackboard so ComputeCombinedHash
        // throws BEFORE this save ever enters WriteCurrentWithMarker.
        fs.SeedFile("root/current/.write_in_progress", "stale");
        ((ISndContext)ctx).State.ProgressBlackboard!.SetValue("bad_text", "\uD800");

        ctx.Save.RequestSaveGame("slot_stale_marker");
        Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());

        // Because THIS save never entered WriteCurrentWithMarker, BeforeSave's mutations
        // to current/extra/ MUST have been rolled back despite the stale marker!
        Assert.False(ctx.ArchiveFileAccess.FileExists("partial.json"));
        using var restored = ctx.ArchiveFileAccess.ReadFile("existing.json");
        Assert.Equal(1, restored["v"].As<int>());
    }

    [Fact]
    public void LoadGameAndMainMenu_NullNodeOrStrategyMetaData_PreservesActiveRunBeforeTeardown()
    {
        var fs = new MemoryFileSystem();
        var (ctx, _) = CreateContext(fs);
        ctx.Runtime.SndWorld.RegisterStrategy(() => new QuitProbeStrategy());
        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        ctx.Runtime.SessionManager.ForegroundSession!.Spawn(
            new SndMetaFluentBuilder("alive").AddLifecycleStrategy(_quitProbeIndex).Build());
        ctx.Save.RequestSaveGame("corrupt_meta_slot");
        ctx.FlushFrame();

        // Corrupt snapshot snd_scene.json with node: null.
        var levelId = ctx.Runtime.SessionManager.ForegroundSession!.LevelId;
        fs.WriteAllText(
            $"root/save_corrupt_meta_slot/level_{levelId}/snd_scene.json",
            """[{"name":"bad","node":null,"strategy":{"lifecycle_indices":[],"active_indices":[]},"data":{"pairs":{}}}]""",
            overwrite: true);

        ctx.Save.RequestLoadGame("corrupt_meta_slot");
        var loadEx = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
        Assert.Contains("NodeMetaData", loadEx.Message, StringComparison.Ordinal);

        // Active run must remain untouched (no BeforeQuit fired).
        Assert.False(((ISndContext)ctx).State.SystemBlackboard.TryGet<bool>("quit_probe_fired").found);
        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession!.FindByName("alive"));

        // Corrupt main-menu snd_scene.json with duplicate entity names: active run must stay intact.
        using var entryNode = ((ISndContext)ctx).Content.FileAccess.ReadFile(((ISndContext)ctx).Content.EntryConfigPath);
        var menuScenePath = entryNode["levels"][levelId]["snd_scene"].AsString();
        fs.WriteAllText(
            menuScenePath,
            """
            [
              {"name":"dup","node":{"pairs":{}},"strategy":{"lifecycle_indices":[],"active_indices":[]},"data":{"pairs":{}}},
              {"name":"dup","node":{"pairs":{}},"strategy":{"lifecycle_indices":[],"active_indices":[]},"data":{"pairs":{}}}
            ]
            """,
            overwrite: true);

        ctx.Lifecycle.RequestLoadMainMenuEntrySave();
        var menuEx = Assert.Throws<InvalidOperationException>(() => ctx.FlushFrame());
        Assert.Contains("Duplicate entity name", menuEx.Message, StringComparison.Ordinal);
        Assert.False(((ISndContext)ctx).State.SystemBlackboard.TryGet<bool>("quit_probe_fired").found);
        Assert.NotNull(ctx.Runtime.SessionManager.ForegroundSession!.FindByName("alive"));
    }

    [Fact]
    public void SaveAndLoadCompleted_MultipleThrowingSubscribers_AggregateExceptions()
    {
        var fs = new MemoryFileSystem();
        var (ctx, _) = CreateContext(fs);
        var shell = (ISndContext)ctx;
        shell.Persistence.Lifecycle.RequestLoadMainMenuEntrySave();
        ctx.FlushFrame();

        void Sub1(string _) => throw new InvalidOperationException("sub_one");
        void Sub2(string _) => throw new InvalidOperationException("sub_two");
        shell.Persistence.Save.SaveCompleted += Sub1;
        shell.Persistence.Save.SaveCompleted += Sub2;
        try
        {
            shell.Persistence.Save.RequestSaveGame("agg_slot");
            var agg = Assert.Throws<AggregateException>(() => ctx.FlushFrame());
            Assert.Equal(2, agg.InnerExceptions.Count);
        }
        finally
        {
            shell.Persistence.Save.SaveCompleted -= Sub1;
            shell.Persistence.Save.SaveCompleted -= Sub2;
        }
    }

    private sealed class CustomHookFileSystem(
        MemoryFileSystem inner,
        Action<string, string>? onCopy = null,
        Action<string>? onDeleteDirectory = null,
        Action<string, string>? onRename = null) : IFileSystem
    {
        public bool Exists(string path) => inner.Exists(path);
        public bool DirectoryExists(string path) => inner.DirectoryExists(path);
        public string ReadAllText(string path) => inner.ReadAllText(path);
        public void WriteAllText(string path, string content, bool overwrite) => inner.WriteAllText(path, content, overwrite);

        public void Copy(string sourcePath, string destinationPath, bool overwrite)
        {
            onCopy?.Invoke(sourcePath, destinationPath);
            inner.Copy(sourcePath, destinationPath, overwrite);
        }

        public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive) =>
            inner.EnumerateFiles(directoryPath, searchPattern, recursive);

        public void CreateDirectory(string directoryPath) => inner.CreateDirectory(directoryPath);
        public void Delete(string path) => inner.Delete(path);
        public string CombinePath(string basePath, string relativePath) => inner.CombinePath(basePath, relativePath);
        public string GetParentDirectory(string path) => inner.GetParentDirectory(path);
        public IEnumerable<string> EnumerateDirectories(string directoryPath) => inner.EnumerateDirectories(directoryPath);
        public void Rename(string sourcePath, string destinationPath)
        {
            onRename?.Invoke(sourcePath, destinationPath);
            inner.Rename(sourcePath, destinationPath);
        }

        public void DeleteDirectory(string directoryPath)
        {
            onDeleteDirectory?.Invoke(directoryPath);
            inner.DeleteDirectory(directoryPath);
        }
    }

    private sealed class UnregisteredPayload;

    [StrategyIndex(_quitProbeIndex)]
    private sealed class QuitProbeStrategy : LifecycleStrategyBase
    {
        public override void BeforeQuit(ISndEntity entity, IBeforeQuitContext ctx) =>
            ctx.SystemBlackboard.SetValue("quit_probe_fired", true);
    }

    [StrategyIndex(_beforeSaveFlushIndex)]
    private sealed class BeforeSaveFlushStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            ctx.ProgressBlackboard!.SetValue("flushed_in_before_save", "yes");
    }

    [StrategyIndex(_beforeSaveWriteExtraIndex)]
    private sealed class BeforeSaveWriteExtraStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx)
        {
            ctx.ArchiveFiles.WriteFile("partial.json", DataSourceNode.CreateObject());
            ctx.ArchiveFiles.WriteFile(
                "existing.json", DataSourceNode.CreateObject().Add("v", DataSourceNode.CreateNumber(999)));
        }
    }

    [StrategyIndex(_beforeSaveBoomIndex)]
    private sealed class BeforeSaveBoomStrategy : LifecycleStrategyBase
    {
        public override void BeforeSave(ISndEntity entity, IBeforeSaveContext ctx) =>
            throw new InvalidOperationException("BEFORE_SAVE_BOOM");
    }

    private sealed class FailOnWriteFileSystem(MemoryFileSystem inner, Func<string, bool> shouldFail) : IFileSystem
    {
        public bool Exists(string path) => inner.Exists(path);
        public bool DirectoryExists(string path) => inner.DirectoryExists(path);
        public string ReadAllText(string path) => inner.ReadAllText(path);

        public void WriteAllText(string path, string content, bool overwrite)
        {
            if (shouldFail(path))
                throw new IOException($"Simulated write failure for '{path}'.");
            inner.WriteAllText(path, content, overwrite);
        }

        public void Copy(string sourcePath, string destinationPath, bool overwrite) =>
            inner.Copy(sourcePath, destinationPath, overwrite);

        public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive) =>
            inner.EnumerateFiles(directoryPath, searchPattern, recursive);

        public void CreateDirectory(string directoryPath) => inner.CreateDirectory(directoryPath);
        public void Delete(string path) => inner.Delete(path);
        public string CombinePath(string basePath, string relativePath) => inner.CombinePath(basePath, relativePath);
        public string GetParentDirectory(string path) => inner.GetParentDirectory(path);
        public IEnumerable<string> EnumerateDirectories(string directoryPath) => inner.EnumerateDirectories(directoryPath);
        public void Rename(string sourcePath, string destinationPath) => inner.Rename(sourcePath, destinationPath);
        public void DeleteDirectory(string directoryPath) => inner.DeleteDirectory(directoryPath);
    }

    private sealed class RequireParentDirectoryFileSystem(MemoryFileSystem inner) : IFileSystem
    {
        public bool Exists(string path) => inner.Exists(path);
        public bool DirectoryExists(string path) => inner.DirectoryExists(path);
        public string ReadAllText(string path) => inner.ReadAllText(path);

        public void WriteAllText(string path, string content, bool overwrite)
        {
            var parent = inner.GetParentDirectory(path);
            if (!string.IsNullOrEmpty(parent) && !inner.DirectoryExists(parent))
                throw new DirectoryNotFoundException($"Parent directory does not exist: '{parent}'.");
            inner.WriteAllText(path, content, overwrite);
        }

        public void Copy(string sourcePath, string destinationPath, bool overwrite) =>
            inner.Copy(sourcePath, destinationPath, overwrite);

        public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive) =>
            inner.EnumerateFiles(directoryPath, searchPattern, recursive);

        public void CreateDirectory(string directoryPath) => inner.CreateDirectory(directoryPath);
        public void Delete(string path) => inner.Delete(path);
        public string CombinePath(string basePath, string relativePath) => inner.CombinePath(basePath, relativePath);
        public string GetParentDirectory(string path) => inner.GetParentDirectory(path);
        public IEnumerable<string> EnumerateDirectories(string directoryPath) => inner.EnumerateDirectories(directoryPath);
        public void Rename(string sourcePath, string destinationPath) => inner.Rename(sourcePath, destinationPath);
        public void DeleteDirectory(string directoryPath) => inner.DeleteDirectory(directoryPath);
    }
}
