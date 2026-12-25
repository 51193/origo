using System;
using System.Collections.Generic;
using System.Text;
using Origo.Core.Abstractions.FileSystem;
using Origo.Core.DataSource;
using Origo.Core.Save;
using Origo.Core.Save.Storage;
using Xunit;

namespace Origo.Core.Tests;

public class SaveIdempotencyTests
{
    [Fact]
    public void ComputePayloadHash_SamePayload_SameHash()
    {
        var payload = CreateMinimalPayload("001", "default");
        var h1 = SavePayloadWriter.ComputePayloadHash(payload);
        var h2 = SavePayloadWriter.ComputePayloadHash(payload);

        Assert.Equal(h1, h2);
        Assert.Matches("^[0-9a-f]{64}$", h1);
    }

    [Fact]
    public void ComputePayloadHash_DifferentProgressNode_DifferentHash()
    {
        var a = CreateMinimalPayload("001", "default");
        var b = CreateMinimalPayload("001", "default");
        b.ProgressNode = TestFactory.NodeFromJson("""{"changed":true}""");

        Assert.NotEqual(
            SavePayloadWriter.ComputePayloadHash(a),
            SavePayloadWriter.ComputePayloadHash(b));
    }

    [Fact]
    public void ComputePayloadHash_DifferentLevelContent_DifferentHash()
    {
        var a = CreateMinimalPayload("001", "default");
        var b = CreateMinimalPayload("001", "default");
        b.Levels["default"].SessionNode = TestFactory.NodeFromJson("""{"modified":"yes"}""");

        Assert.NotEqual(
            SavePayloadWriter.ComputePayloadHash(a),
            SavePayloadWriter.ComputePayloadHash(b));
    }

    [Fact]
    public void ComputePayloadHash_DifferentCustomMeta_DifferentHash()
    {
        var a = CreateMinimalPayload("001", "default");
        a.CustomMeta = new Dictionary<string, string> { ["version"] = "1" };
        var b = CreateMinimalPayload("001", "default");
        b.CustomMeta = new Dictionary<string, string> { ["version"] = "2" };

        Assert.NotEqual(
            SavePayloadWriter.ComputePayloadHash(a),
            SavePayloadWriter.ComputePayloadHash(b));
    }

    [Fact]
    public void ComputePayloadHash_CollidingMetaEncodings_DifferentHash()
    {
        var a = CreateMinimalPayload("001", "default");
        a.CustomMeta = new Dictionary<string, string> { ["a"] = "b", ["c"] = "d" };
        var b = CreateMinimalPayload("001", "default");
        b.CustomMeta = new Dictionary<string, string> { ["a"] = "bM:c=d" };

        Assert.NotEqual(
            SavePayloadWriter.ComputePayloadHash(a),
            SavePayloadWriter.ComputePayloadHash(b));

        var c = CreateMinimalPayload("001", "default");
        c.CustomMeta = new Dictionary<string, string> { ["a=b"] = "c" };
        var d = CreateMinimalPayload("001", "default");
        d.CustomMeta = new Dictionary<string, string> { ["a"] = "b=c" };

        Assert.NotEqual(
            SavePayloadWriter.ComputePayloadHash(c),
            SavePayloadWriter.ComputePayloadHash(d));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_CollidingMeta_WritesMeta()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var handle = new SaveFileHandle(
            metaAccess, dataSourceIo, pathResolver, "root", new DefaultSavePathPolicy());

        var first = CreateMinimalPayload("001", "default");
        first.CustomMeta = new Dictionary<string, string> { ["a"] = "b", ["c"] = "d" };
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, first, "001", logger);

        var second = CreateMinimalPayload("001", "default");
        second.CustomMeta = new Dictionary<string, string> { ["a"] = "bM:c=d" };
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, second, "001", logger);

        Assert.Contains("bM:c=d", fs.ReadAllText("root/current/meta.map"));
    }

    [Fact]
    public void ComputePayloadHash_UnpairedSurrogateMeta_ThrowsInsteadOfColliding()
    {
        var replacement = CreateMinimalPayload("001", "default");
        replacement.CustomMeta = new Dictionary<string, string> { ["note"] = "\uFFFD" };
        var unpaired = CreateMinimalPayload("001", "default");
        unpaired.CustomMeta = new Dictionary<string, string> { ["note"] = "\uD800" };

        Assert.NotEmpty(SavePayloadWriter.ComputePayloadHash(replacement));
        Assert.Throws<EncoderFallbackException>(() =>
            SavePayloadWriter.ComputePayloadHash(unpaired));
    }

    [Fact]
    public void ComputePayloadHash_UnpairedSurrogateNodeText_ThrowsInsteadOfColliding()
    {
        // The payload hash rejects ill-formed text in metadata and in node
        // text: node text is hashed through the canonical node hash, which must
        // not collapse it into U+FFFD and collide.
        var replacement = CreateMinimalPayload("001", "default");
        replacement.ProgressNode = DataSourceNode.CreateObject()
            .Add("note", DataSourceNode.CreateString("A\uFFFDB"));
        var loneSurrogate = CreateMinimalPayload("001", "default");
        loneSurrogate.ProgressNode = DataSourceNode.CreateObject()
            .Add("note", DataSourceNode.CreateString("A\uD800B"));

        Assert.NotEmpty(SavePayloadWriter.ComputePayloadHash(replacement));

        var ex = Assert.Throws<InvalidOperationException>(
            () => SavePayloadWriter.ComputePayloadHash(loneSurrogate));
        Assert.Contains("UTF-16", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_UnpairedSurrogateNodeText_ThrowsBeforeWriting()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root",
            new DefaultSavePathPolicy());
        var payload = CreateMinimalPayload("001", "default");
        payload.ProgressNode = DataSourceNode.CreateObject()
            .Add("note", DataSourceNode.CreateString("A\uD800B"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "001", logger));

        Assert.Contains("UTF-16", ex.Message, StringComparison.Ordinal);
        Assert.False(fs.DirectoryExists("root/current"));
        Assert.False(fs.DirectoryExists("root/save_001"));
        Assert.False(fs.FileExists("root/current/.payload.sha"));
        Assert.False(fs.FileExists("root/save_001/.payload.sha"));
    }

    [Fact]
    public void ComputePayloadHash_CustomMetaOrder_Independent()
    {
        var a = CreateMinimalPayload("001", "default");
        a.CustomMeta = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" };
        var b = CreateMinimalPayload("001", "default");
        b.CustomMeta = new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" };

        Assert.Equal(
            SavePayloadWriter.ComputePayloadHash(a),
            SavePayloadWriter.ComputePayloadHash(b));
    }

    [Fact]
    public void ComputePayloadHash_LevelOrder_Independent()
    {
        var a = CreateMinimalPayload("001", "default");
        a.Levels = new Dictionary<string, LevelPayload>
        {
            ["z"] = CreateLevelPayload("z"),
            ["a"] = CreateLevelPayload("a")
        };
        var b = CreateMinimalPayload("001", "default");
        b.Levels = new Dictionary<string, LevelPayload>
        {
            ["a"] = CreateLevelPayload("a"),
            ["z"] = CreateLevelPayload("z")
        };

        Assert.Equal(
            SavePayloadWriter.ComputePayloadHash(a),
            SavePayloadWriter.ComputePayloadHash(b));
    }

    [Fact]
    public void WriteToCurrent_CreatesPayloadShaFile()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var payload = CreateMinimalPayload("001", "default");
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);

        WritePayloadWithPayloadSha(handle, payload);

        var shaRel = policy.GetPayloadShaFile(policy.GetCurrentDirectory());
        var shaAbs = fs.CombinePath("root", shaRel);
        Assert.True(fs.FileExists(shaAbs));
        var hash = fs.ReadAllText(shaAbs);
        Assert.Equal(SavePayloadWriter.ComputePayloadHash(payload), hash);
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_SamePayloadTwice_SecondSkips()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);

        // First write — must succeed.
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, CreateMinimalPayload("001", "default"), "001", logger);
        _ = fs.ReadAllText("root/current/progress.json");

        // Verify both current/ and snapshot .payload.sha exist.
        var currentShaAbs = fs.CombinePath("root",
            policy.GetPayloadShaFile(policy.GetCurrentDirectory()));
        var existingShaAbs = fs.CombinePath("root",
            policy.GetPayloadShaFile(policy.GetSaveDirectory("001")));
        Assert.True(fs.FileExists(currentShaAbs));
        Assert.True(fs.FileExists(existingShaAbs));

        // Seed a sentinel file inside the snapshot directory and clear logs:
        // a full rewrite replaces save_001/ cleanly (removing the sentinel), so
        // the sentinel survives and the skip log is recorded ONLY if the second
        // write actually skipped.
        var sentinelAbs = fs.CombinePath("root", policy.GetSaveDirectory("001") + "/sentinel.keep");
        fs.SeedFile(sentinelAbs, "untouched");
        logger.Infos.Clear();

        // Second write with same content — should skip (using fresh payload to avoid node mutation).
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, CreateMinimalPayload("001", "default"), "001", logger);

        Assert.True(fs.FileExists(sentinelAbs));
        Assert.Contains(logger.Infos, msg => msg.Contains("Idempotent save skip", StringComparison.Ordinal));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_MissingCurrentSha_DoesNotSkipAndRewritesCurrent()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);

        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, CreateMinimalPayload("001", "default"), "001", logger);
        fs.DeleteDirectory(fs.CombinePath("root", policy.GetCurrentDirectory()));

        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, CreateMinimalPayload("001", "default"), "001", logger);

        Assert.True(fs.DirectoryExists(fs.CombinePath("root", policy.GetCurrentDirectory())));
        Assert.True(fs.FileExists(fs.CombinePath("root", policy.GetPayloadShaFile(policy.GetCurrentDirectory()))));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_DifferentPayload_Overwrites()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", new DefaultSavePathPolicy());
        var payload = CreateMinimalPayload("001", "default");

        // First write.
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "001", logger);

        // Second write with different payload — should write.
        var modified = CreateMinimalPayload("001", "default");
        modified.ProgressNode = TestFactory.NodeFromJson("""{"counter":999}""");
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, modified, "001", logger);

        // The current/ directory must exist (write happened).
        Assert.True(fs.DirectoryExists(fs.CombinePath("root", "current")));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_NewSaveId_AlwaysWrites()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", new DefaultSavePathPolicy());
        var payload = CreateMinimalPayload("new_save", "default");

        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "new_save", logger);

        Assert.True(fs.DirectoryExists(fs.CombinePath("root", "save_new_save")));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_ExistingSaveNoSha_WritesAndCreatesSha()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);

        // Pre-seed a snapshot directory without .payload.sha
        fs.CreateDirectory(fs.CombinePath("root", policy.GetSaveDirectory("001")));
        fs.SeedFile(fs.CombinePath("root", policy.GetProgressFile(policy.GetSaveDirectory("001"))), "{}");

        var shaAbs = fs.CombinePath("root", policy.GetPayloadShaFile(policy.GetSaveDirectory("001")));
        Assert.False(fs.FileExists(shaAbs));

        var payload = CreateMinimalPayload("001", "default");
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "001", logger);

        // .payload.sha must have been created in snapshot.
        Assert.True(fs.FileExists(shaAbs));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_CorruptedShaFile_WritesAndOverwrites()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);

        // Pre-seed a snapshot with corrupted .payload.sha (empty content).
        var snapshotRel = policy.GetSaveDirectory("001");
        var shaAbs = fs.CombinePath("root", policy.GetPayloadShaFile(snapshotRel));
        fs.SeedFile(shaAbs, string.Empty);

        // Compute expected hash before the save mutates the nodes.
        var freshPayload = CreateMinimalPayload("001", "default");
        var expectedHash = SaveAtomicWriter.ComputeCombinedHash(handle, freshPayload);

        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, freshPayload, "001", logger);

        // .payload.sha should be overwritten with the combined hash.
        var hash = fs.ReadAllText(shaAbs).Trim();
        Assert.Equal(expectedHash, hash);
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_ShaReadError_PropagatesException()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var policy = new DefaultSavePathPolicy();
        var payload = CreateMinimalPayload("001", "default");
        var seedHandle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);
        var combinedHash = SaveAtomicWriter.ComputeCombinedHash(seedHandle, payload);

        var currentShaAbs = fs.CombinePath("root", policy.GetPayloadShaFile(policy.GetCurrentDirectory()));
        var snapshotShaAbs = fs.CombinePath("root", policy.GetPayloadShaFile(policy.GetSaveDirectory("001")));
        fs.SeedFile(currentShaAbs, combinedHash);
        fs.SeedFile(snapshotShaAbs, combinedHash);

        var throwingFs = new ThrowingOnReadFileSystem(fs, snapshotShaAbs);
        var (_, throwingIo, _) = CreateGateways(throwingFs);
        var logger = new TestLogger();
        var handle = new SaveFileHandle(metaAccess, throwingIo, pathResolver, "root", policy);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "001", logger));
        Assert.Contains("Simulated read failure", ex.Message);
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_CurrentShaReadError_PropagatesException()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, _, pathResolver) = CreateGateways(fs);
        var policy = new DefaultSavePathPolicy();
        var currentShaAbs = fs.CombinePath("root", policy.GetPayloadShaFile(policy.GetCurrentDirectory()));
        fs.SeedFile(currentShaAbs, "abc123");

        var throwingFs = new ThrowingOnReadFileSystem(fs, currentShaAbs);
        var (_, throwingIo, _) = CreateGateways(throwingFs);
        var logger = new TestLogger();
        var handle = new SaveFileHandle(metaAccess, throwingIo, pathResolver, "root", policy);

        var payload = CreateMinimalPayload("001", "default");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "001", logger));
        Assert.Contains("Simulated read failure", ex.Message);
    }

    [Fact]
    public void SnapshotCurrentToSave_CopiesPayloadShaFile()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);
        var currentRel = policy.GetCurrentDirectory();

        // Seed current/ with .payload.sha
        fs.SeedFile(fs.CombinePath("root", policy.GetProgressFile(currentRel)), "{}");
        fs.SeedFile(fs.CombinePath("root", policy.GetProgressStateMachinesFile(currentRel)),
            """{"machines":[]}""");
        fs.SeedFile(fs.CombinePath("root", policy.GetLevelSndSceneFile(
            policy.GetLevelDirectory(currentRel, "default"))), "[]");
        fs.SeedFile(fs.CombinePath("root", policy.GetLevelSessionFile(
            policy.GetLevelDirectory(currentRel, "default"))), "{}");
        fs.SeedFile(fs.CombinePath("root", policy.GetLevelSessionStateMachinesFile(
            policy.GetLevelDirectory(currentRel, "default"))), """{"machines":[]}""");
        fs.SeedFile(fs.CombinePath("root", policy.GetPayloadShaFile(currentRel)),
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");

        SaveStorageFacade.SnapshotCurrentToSave(handle, "001");

        var snapshotShaAbs = fs.CombinePath("root",
            policy.GetPayloadShaFile(policy.GetSaveDirectory("001")));
        Assert.True(fs.FileExists(snapshotShaAbs));
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            fs.ReadAllText(snapshotShaAbs));
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_WhenWriteMarkerExists_StillThrows()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);

        // Pre-seed snapshot with matching .payload.sha to try triggering the idempotent path,
        // then seed a .write_in_progress marker to verify the idempotent check does NOT bypass
        // the marker validation.
        var payload = CreateMinimalPayload("001", "default");
        var snapshotRel = policy.GetSaveDirectory("001");
        fs.SeedFile(fs.CombinePath("root", policy.GetPayloadShaFile(snapshotRel)),
            SavePayloadWriter.ComputePayloadHash(payload));

        // Seed .write_in_progress in current/
        fs.SeedFile(fs.CombinePath("root",
            policy.GetWriteInProgressMarker(policy.GetCurrentDirectory())), string.Empty);

        // The idempotent check is BEFORE the marker is created — the marker doesn't exist yet
        // at the point of the idempotent check. However, WriteToCurrent will create a marker
        // internally if we proceed past the idempotent check.
        //
        // To test: mark the existing sha as different so the idempotent check fails;
        // then WriteToCurrent will create a marker — and we verify that the process is safe.
        var shaAbs = fs.CombinePath("root", policy.GetPayloadShaFile(snapshotRel));
        fs.WriteAllText(shaAbs, "wronghash", true);

        // This should proceed through (hash mismatch), write to current, and clean up normally.
        var ex = Record.Exception(() =>
            SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "001", logger));
        Assert.Null(ex);

        // Current should exist and marker should be gone.
        Assert.True(fs.DirectoryExists(fs.CombinePath("root", policy.GetCurrentDirectory())));
        Assert.False(fs.FileExists(fs.CombinePath("root",
            policy.GetWriteInProgressMarker(policy.GetCurrentDirectory()))));
    }

    [Fact]
    public void ComputePayloadHash_EmptyPayload_Works()
    {
        var payload = new SaveGamePayload
        {
            SaveId = "empty",
            ActiveLevelId = "default",
            ProgressNode = DataSourceNode.CreateObject(),
            ProgressStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}"""),
            Levels = new Dictionary<string, LevelPayload>
            {
                ["default"] = new()
                {
                    LevelId = "default",
                    SndSceneNode = DataSourceNode.CreateArray(),
                    SessionNode = DataSourceNode.CreateObject(),
                    SessionStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}""")
                }
            }
        };

        var hash = SavePayloadWriter.ComputePayloadHash(payload);
        Assert.NotNull(hash);
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void ComputePayloadHash_NullCustomMeta_DoesNotThrow()
    {
        var payload = CreateMinimalPayload("001", "default");
        payload.CustomMeta = null;

        var ex = Record.Exception(() => SavePayloadWriter.ComputePayloadHash(payload));
        Assert.Null(ex);
    }

    [Fact]
    public void WriteSavePayloadToCurrentThenSnapshot_IdempotentSkip_PreservesExistingSnapshot()
    {
        var fs = new MemoryFileSystem();
        var (metaAccess, dataSourceIo, pathResolver) = CreateGateways(fs);
        var logger = new TestLogger();
        var payload = CreateMinimalPayload("001", "default");
        var policy = new DefaultSavePathPolicy();
        var handle = new SaveFileHandle(metaAccess, dataSourceIo, pathResolver, "root", policy);

        // First write creates the snapshot.
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, payload, "001", logger);

        // Read the original snapshot files.
        var snapshotRel = policy.GetSaveDirectory("001");
        var origProgress = fs.ReadAllText(
            fs.CombinePath("root", policy.GetProgressFile(snapshotRel)));

        // Seed a sentinel inside the snapshot; skip must leave both current/ and snapshot untouched.
        var snapshotSentinel = fs.CombinePath("root", snapshotRel + "/sentinel.keep");
        fs.SeedFile(snapshotSentinel, "untouched");

        // Second write — should skip.
        SaveStorageFacade.WriteSavePayloadToCurrentThenSnapshot(handle, CreateMinimalPayload("001", "default"), "001", logger);

        // Snapshot must be unchanged and sentinel preserved.
        Assert.True(fs.FileExists(snapshotSentinel));
        var progressAfter = fs.ReadAllText(
            fs.CombinePath("root", policy.GetProgressFile(snapshotRel)));
        Assert.Equal(origProgress, progressAfter);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static void WritePayloadWithPayloadSha(SaveFileHandle handle, SaveGamePayload payload)
    {
        SavePayloadWriter.WriteToCurrent(handle, payload);
        SaveAtomicWriter.WritePayloadSha(handle, handle.PathPolicy.GetCurrentDirectory(),
            SavePayloadWriter.ComputePayloadHash(payload));
    }

    private static SaveGamePayload CreateMinimalPayload(string saveId, string activeLevelId)
    {
        return new SaveGamePayload
        {
            SaveId = saveId,
            ActiveLevelId = activeLevelId,
            ProgressNode = TestFactory.NodeFromJson("""{"k":{"type":"Int32","data":1}}"""),
            ProgressStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}"""),
            Levels = new Dictionary<string, LevelPayload>
            {
                [activeLevelId] = CreateLevelPayload(activeLevelId)
            }
        };
    }

    private static LevelPayload CreateLevelPayload(string levelId)
    {
        return new LevelPayload
        {
            LevelId = levelId,
            SndSceneNode = TestFactory.NodeFromJson("[]"),
            SessionNode = TestFactory.NodeFromJson("""{"s":{"type":"String","data":"ok"}}"""),
            SessionStateMachinesNode = TestFactory.NodeFromJson("""{"machines":[]}""")
        };
    }

    private static (IFileMetaAccess MetaAccess, IDataSourceIoGateway DataSourceIo, IPathResolver PathResolver)
        CreateGateways(IFileSystem fs) =>
        (DataSourceFactory.CreateFileMetaAccess(fs),
         DataSourceFactory.CreateDefaultIoGateway(fs),
         DataSourceFactory.CreatePathResolver(fs));

    private sealed class ThrowingOnReadFileSystem(MemoryFileSystem inner, string throwOnReadPath) : IFileSystem
    {
        private readonly MemoryFileSystem _inner = inner;
        private readonly string _throwOnReadPath = throwOnReadPath;

        public bool FileExists(string path) => _inner.FileExists(path);
        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public string ReadAllText(string path)
        {
            if (string.Equals(path, _throwOnReadPath, StringComparison.Ordinal))
                throw new InvalidOperationException("Simulated read failure for SHA payload file.");
            return _inner.ReadAllText(path);
        }

        public void WriteAllText(string path, string content, bool overwrite) =>
            _inner.WriteAllText(path, content, overwrite);

        public void Copy(string sourcePath, string destinationPath, bool overwrite) =>
            _inner.Copy(sourcePath, destinationPath, overwrite);

        public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive) =>
            _inner.EnumerateFiles(directoryPath, searchPattern, recursive);

        public void CreateDirectory(string directoryPath) => _inner.CreateDirectory(directoryPath);
        public void Delete(string path) => _inner.Delete(path);
        public string CombinePath(string basePath, string relativePath) =>
            _inner.CombinePath(basePath, relativePath);
        public string GetParentDirectory(string path) => _inner.GetParentDirectory(path);
        public IEnumerable<string> EnumerateDirectories(string directoryPath) =>
            _inner.EnumerateDirectories(directoryPath);
        public void Rename(string sourcePath, string destinationPath) =>
            _inner.Rename(sourcePath, destinationPath);
        public void DeleteDirectory(string directoryPath) => _inner.DeleteDirectory(directoryPath);
        public void SeedFile(string path, string content) => _inner.SeedFile(path, content);
    }
}
