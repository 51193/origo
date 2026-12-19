using Origo.Core.Abstractions.FileSystem;
using Origo.Core.DataSource;
using Origo.Core.Save;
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
        var (found, n) = loaded.TryGet<int>("n");

        Assert.True(found);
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

        Assert.False(fs.Exists(path + ".tmp.json"), "Temp file should be cleaned up after successful atomic write.");
        Assert.True(fs.Exists(path));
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
        var (found, v) = loaded.TryGet<int>("k");
        Assert.True(found);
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

        Assert.True(fs.Exists(tmpPath));

        var board = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        board.LoadFromDisk();

        Assert.False(fs.Exists(tmpPath), "Stale temp file should be deleted on load.");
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

        Assert.False(fs.Exists(path + ".bak.json"), "Backup file should be deleted after a successful write.");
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
        Assert.False(fs.Exists(path));

        var recovered = new PersistentBlackboard(metaAccess, pathResolver, path, dataSourceIo, registry, new Blackboard.Blackboard());
        recovered.LoadFromDisk();

        Assert.True(fs.Exists(path), "Primary file should be restored from the backup.");
        Assert.False(fs.Exists(path + ".bak.json"), "Backup should be consumed by recovery.");
        var (found, v) = recovered.TryGet<int>("k");
        Assert.True(found);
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

        var (found, note) = board.TryGet<string>("note");
        Assert.True(found);
        Assert.Null(note);
    }

    [Fact]
    public void PersistentBlackboard_BackupDeleteFailureAfterCommitRename_KeepsMemoryAlignedWithDisk()
    {
        var inner = new MemoryFileSystem();
        var failBakDelete = false;
        var fs = new HookDeleteFileSystem(inner, path =>
        {
            if (failBakDelete && path.EndsWith(".bak.json", System.StringComparison.Ordinal))
                throw new System.IO.IOException("simulated post-commit .bak.json lock");
        });
        var (metaAccess, pathResolver, dataSourceIo, registry) = CreateDeps(fs);
        var filePath = "user://origo/system.json";
        var board = new PersistentBlackboard(metaAccess, pathResolver, filePath, dataSourceIo, registry, new Blackboard.Blackboard());

        board.SetValue("score", 10);
        failBakDelete = true;

        // Post-commit .bak.json delete failure throws, but disk already committed score=20,
        // so memory must NOT be reverted back to 10.
        Assert.Throws<System.IO.IOException>(() => board.SetValue("score", 20));
        Assert.Equal((true, 20), board.TryGet<int>("score"));

        failBakDelete = false;
        var reloaded = new PersistentBlackboard(metaAccess, pathResolver, filePath, dataSourceIo, registry, new Blackboard.Blackboard());
        reloaded.LoadFromDisk();
        Assert.Equal((true, 20), reloaded.TryGet<int>("score"));

        // Same contract for Remove after commit rename.
        failBakDelete = true;
        Assert.Throws<System.IO.IOException>(() => board.Remove("score"));
        Assert.False(board.ContainsKey("score"));
        failBakDelete = false;
        reloaded.LoadFromDisk();
        Assert.False(reloaded.ContainsKey("score"));
    }

    private sealed class HookDeleteFileSystem(MemoryFileSystem inner, System.Action<string> onDelete) : IFileSystem
    {
        public bool Exists(string path) => inner.Exists(path);
        public bool DirectoryExists(string path) => inner.DirectoryExists(path);
        public string ReadAllText(string path) => inner.ReadAllText(path);
        public void WriteAllText(string path, string content, bool overwrite) => inner.WriteAllText(path, content, overwrite);
        public void Copy(string sourcePath, string destinationPath, bool overwrite) => inner.Copy(sourcePath, destinationPath, overwrite);
        public System.Collections.Generic.IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive) =>
            inner.EnumerateFiles(directoryPath, searchPattern, recursive);
        public void CreateDirectory(string directoryPath) => inner.CreateDirectory(directoryPath);
        public void Delete(string path)
        {
            onDelete(path);
            inner.Delete(path);
        }
        public string CombinePath(string basePath, string relativePath) => inner.CombinePath(basePath, relativePath);
        public string GetParentDirectory(string path) => inner.GetParentDirectory(path);
        public System.Collections.Generic.IEnumerable<string> EnumerateDirectories(string directoryPath) =>
            inner.EnumerateDirectories(directoryPath);
        public void Rename(string sourcePath, string destinationPath) => inner.Rename(sourcePath, destinationPath);
        public void DeleteDirectory(string directoryPath) => inner.DeleteDirectory(directoryPath);
    }
}
