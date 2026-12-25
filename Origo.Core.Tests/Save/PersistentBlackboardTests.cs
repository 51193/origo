using System;
using System.Collections.Generic;
using System.IO;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.DataSource;
using Origo.Core.Save;
using Origo.Core.Snd.Metadata;
using Xunit;

namespace Origo.Core.Tests;

public class PersistentBlackboardTests
{
    private static (IFileMetaAccess metaAccess, IPathResolver pathResolver, IDataSourceIoGateway dataSourceIo, DataSourceConverterRegistry registry) CreateDeps(IFileSystem fs)
    {
        return (
            DataSourceFactory.CreateFileMetaAccess(fs),
            DataSourceFactory.CreatePathResolver(fs),
            TestFactory.CreateIoGateway(fs),
            TestFactory.CreateRegistry()
        );
    }

    [Fact]
    public void PersistentBlackboard_SetAndLoadFromDisk_Works()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());

        board.SetValue("n", 7);
        var loaded = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        loaded.LoadFromDisk();
        Assert.True(loaded.TryGet<int>("n", out var n));
        Assert.Equal(7, n);
    }

    [Fact]
    public void PersistentBlackboard_Clear_PersistsEmptyData()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        board.SetValue("x", 1);
        board.Clear();

        using var node = dataSourceIo.ReadTree(path);
        Assert.Equal(DataSourceNodeKind.Map, node.Kind);
        Assert.Empty(node.Keys);
    }

    [Fact]
    public void PersistentBlackboard_WriteUsesTempAndRename()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        board.SetValue("k", 42);

        Assert.False(fs.FileExists(path + ".tmp.json"), "Temp file should be cleaned up after successful atomic write.");
        Assert.True(fs.FileExists(path));
    }

    [Fact]
    public void PersistentBlackboard_UpdatedValue_OverwritesViaAtomicRename()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());

        board.SetValue("k", 1);
        board.SetValue("k", 2);

        var loaded = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        loaded.LoadFromDisk();
        Assert.True(loaded.TryGet<int>("k", out var v));
        Assert.Equal(2, v);
    }

    [Fact]
    public void PersistentBlackboard_StaleTempFile_CleanedUpOnLoad()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var tmpPath = path + ".tmp.json";

        fs.WriteAllText(tmpPath, "{}", true);

        Assert.True(fs.FileExists(tmpPath));

        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        board.LoadFromDisk();

        Assert.False(fs.FileExists(tmpPath), "Stale temp file should be deleted on load.");
    }

    [Fact]
    public void PersistentBlackboard_SuccessfulWrite_LeavesNoBackupFile()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());

        board.SetValue("k", 1);
        board.SetValue("k", 2);

        Assert.False(fs.FileExists(path + ".bak.json"), "Backup file should be deleted after a successful write.");
    }

    [Fact]
    public void PersistentBlackboard_LoadFromDisk_RecoversPreviousVersionFromBackup()
    {
        // Simulates a crash between "rename primary to backup" and
        // "rename temp to primary": the primary file is missing and the
        // backup still holds the previous version.
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        board.SetValue("k", 42);

        fs.Rename(path, path + ".bak.json");
        Assert.False(fs.FileExists(path));

        var recovered = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        recovered.LoadFromDisk();

        Assert.True(fs.FileExists(path), "Primary file should be restored from the backup.");
        Assert.False(fs.FileExists(path + ".bak.json"), "Backup should be consumed by recovery.");
        Assert.True(recovered.TryGet<int>("k", out var v));
        Assert.Equal(42, v);
    }

    [Fact]
    public void PersistentBlackboard_TryGet_StoredNullString_ReturnsFoundNull()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var path = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());

        board.SetValue<string?>("note", null);

        Assert.True(board.TryGet<string>("note", out var note));
        Assert.Null(note);
    }

    [Fact]
    public void PersistentBlackboard_BackupDeleteFailureAfterCommitRename_SucceedsLogsWarningAndKeepsMemoryAligned()
    {
        var inner = new MemoryFileSystem();
        var failBakDelete = false;
        var fs = new HookFileSystem(inner, onDelete: path =>
        {
            if (failBakDelete && path.EndsWith(".bak.json", StringComparison.Ordinal))
                throw new IOException("simulated post-commit .bak.json lock");
        });
        var logger = new TestLogger();
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var filePath = "user://origo/system.json";
        var board = new PersistentBlackboard(
            metaAccess, pathResolver, filePath, dataSourceIo, registry, new Blackboard.Blackboard(), logger);

        board.SetValue("score", 10);
        failBakDelete = true;

        // Post-commit .bak.json delete failure is best-effort: SetValue succeeds with a
        // warning logged, memory and disk both reflect score=20, and .bak.json is cleaned
        // up on the next LoadFromDisk/Persist.
        board.SetValue("score", 20);
        Assert.True(board.TryGet<int>("score", out var boardScore));
        Assert.Equal(20, boardScore);
        Assert.Contains(logger.Warnings, w => w.Contains(".bak.json", StringComparison.Ordinal));
        Assert.True(inner.FileExists(filePath + ".bak.json"));

        failBakDelete = false;
        var reloaded = new PersistentBlackboard(metaAccess, pathResolver, filePath, dataSourceIo, registry, new Blackboard.Blackboard());
        reloaded.LoadFromDisk();
        Assert.True(reloaded.TryGet<int>("score", out var reloadedScore));
        Assert.Equal(20, reloadedScore);
        Assert.False(inner.FileExists(filePath + ".bak.json"));

        // Same contract for Remove after commit rename.
        failBakDelete = true;
        Assert.True(board.Remove("score"));
        Assert.False(board.ContainsKey("score"));
        Assert.True(inner.FileExists(filePath + ".bak.json"));
        failBakDelete = false;
        reloaded.LoadFromDisk();
        Assert.False(reloaded.ContainsKey("score"));
        Assert.False(inner.FileExists(filePath + ".bak.json"));
    }

    [Fact]
    public void PersistentBlackboard_PersistFailure_RollsBackInMemoryState()
    {
        var innerFs = new MemoryFileSystem();
        var failWrites = false;
        var fs = new HookFileSystem(innerFs, onWriteAllText: _ =>
        {
            if (failWrites)
                throw new IOException("disk full");
        });
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var bb = new PersistentBlackboard(metaAccess, pathResolver, "root", dataSourceIo, registry, new Blackboard.Blackboard());
        bb.SetValue("initial", 10);

        failWrites = true;

        Assert.Throws<IOException>(() => bb.SetValue("initial", 99));
        Assert.True(bb.TryGet<int>("initial", out var afterSet));
        Assert.Equal(10, afterSet);

        Assert.Throws<IOException>(() => bb.Remove("initial"));
        Assert.True(bb.TryGet<int>("initial", out var afterRemove));
        Assert.Equal(10, afterRemove);

        Assert.Throws<IOException>(() => bb.Clear());
        Assert.True(bb.TryGet<int>("initial", out var afterClear));
        Assert.Equal(10, afterClear);

        Assert.Throws<IOException>(() => bb.DeserializeAll(new Dictionary<string, TypedData>
        {
            ["other"] = TypedData.From(5),
        }));
        Assert.True(bb.TryGet<int>("initial", out var afterDeserialize));
        Assert.Equal(10, afterDeserialize);
        Assert.False(bb.ContainsKey("other"));
    }
}
