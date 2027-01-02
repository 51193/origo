using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Origo.Core.DataSource;
using Origo.Core.DataSource.Codec;
using Origo.Core.Save.Storage;
using Origo.GodotAdapter.FileSystem;
using Origo.GodotAdapter.Integration.Tests.Runner;

namespace Origo.GodotAdapter.Integration.Tests;

public class GodotDirectoryOperationsIntegrationTests
{
    [IntegrationTest(Description = "Create directory and verify Exists returns true")]
    public void Create_And_Exists_ReturnsTrue()
    {
        var dir = "user://test_dir_ops_dir";

        GodotDirectoryOperations.Create(dir);
        IntegrationTestRunner.Assert(
            GodotDirectoryOperations.Exists(dir),
            "Directory should exist after creation.");

        // Cleanup with explicit recursive delete
        using var da = DirAccess.Open("user://");
        da?.Remove("test_dir_ops_dir");
    }

    [IntegrationTest(Description = "EnumerateFiles returns only matching files")]
    public void EnumerateFiles_ReturnsMatchingFiles()
    {
        var dir = "user://test_dir_enum";
        GodotDirectoryOperations.Create(dir);
        GodotFileOperations.WriteAllText("user://test_dir_enum/a.txt", "a", overwrite: true);
        GodotFileOperations.WriteAllText("user://test_dir_enum/b.txt", "b", overwrite: true);
        GodotFileOperations.WriteAllText("user://test_dir_enum/c.dat", "c", overwrite: true);

        var txtFiles = GodotDirectoryOperations.EnumerateFiles(dir, "*.txt", recursive: false).ToList();
        IntegrationTestRunner.AssertEqual(2, txtFiles.Count, "txt file count");

        // Cleanup
        using var da = DirAccess.Open("user://");
        da?.Remove("test_dir_enum/a.txt");
        using var da2 = DirAccess.Open("user://");
        da2?.Remove("test_dir_enum/b.txt");
        using var da3 = DirAccess.Open("user://");
        da3?.Remove("test_dir_enum/c.dat");
        using var da4 = DirAccess.Open("user://");
        da4?.Remove("test_dir_enum");
    }

    [IntegrationTest(Description = "EnumerateFiles non-recursive skips subdirectory contents")]
    public void EnumerateFiles_NonRecursive_SkipsSubdirs()
    {
        var dir = "user://test_dir_nonrec";
        var sub = "user://test_dir_nonrec/sub";
        GodotDirectoryOperations.Create(dir);
        GodotDirectoryOperations.Create(sub);
        GodotFileOperations.WriteAllText($"{dir}/root.txt", "r", overwrite: true);
        GodotFileOperations.WriteAllText($"{sub}/sub.txt", "s", overwrite: true);

        var files = GodotDirectoryOperations.EnumerateFiles(dir, "*.txt", recursive: false).ToList();
        IntegrationTestRunner.AssertEqual(1, files.Count, "non-recursive file count");

        // Cleanup
        using var da = DirAccess.Open("user://");
        da?.Remove("test_dir_nonrec/sub/sub.txt");
        using var da2 = DirAccess.Open("user://");
        da2?.Remove("test_dir_nonrec/sub");
        using var da3 = DirAccess.Open("user://");
        da3?.Remove("test_dir_nonrec/root.txt");
        using var da4 = DirAccess.Open("user://");
        da4?.Remove("test_dir_nonrec");
    }

    [IntegrationTest(Description = "EnumerateFiles recursive includes subdirectory contents")]
    public void EnumerateFiles_Recursive_IncludesSubdirs()
    {
        var dir = "user://test_dir_rec";
        var sub = "user://test_dir_rec/sub";
        GodotDirectoryOperations.Create(dir);
        GodotDirectoryOperations.Create(sub);
        GodotFileOperations.WriteAllText($"{dir}/root.txt", "r", overwrite: true);
        GodotFileOperations.WriteAllText($"{sub}/sub.txt", "s", overwrite: true);

        var files = GodotDirectoryOperations.EnumerateFiles(dir, "*.txt", recursive: true).ToList();
        IntegrationTestRunner.AssertEqual(2, files.Count, "recursive file count");

        // Cleanup
        using var da = DirAccess.Open("user://");
        da?.Remove("test_dir_rec/sub/sub.txt");
        using var da2 = DirAccess.Open("user://");
        da2?.Remove("test_dir_rec/sub");
        using var da3 = DirAccess.Open("user://");
        da3?.Remove("test_dir_rec/root.txt");
        using var da4 = DirAccess.Open("user://");
        da4?.Remove("test_dir_rec");
    }

    [IntegrationTest(Description = "EnumerateDirectories returns subdirectories")]
    public void EnumerateDirectories_ReturnsSubdirs()
    {
        var dir = "user://test_dir_enum_dirs";
        GodotDirectoryOperations.Create(dir);
        GodotDirectoryOperations.Create($"{dir}/sub1");
        GodotDirectoryOperations.Create($"{dir}/sub2");

        var dirs = GodotDirectoryOperations.EnumerateDirectories(dir).ToList();
        IntegrationTestRunner.Assert(dirs.Count >= 2, "Should enumerate at least 2 subdirectories.");

        // Cleanup
        using var da = DirAccess.Open("user://");
        da?.Remove("test_dir_enum_dirs/sub1");
        using var da2 = DirAccess.Open("user://");
        da2?.Remove("test_dir_enum_dirs/sub2");
        using var da3 = DirAccess.Open("user://");
        da3?.Remove("test_dir_enum_dirs");
    }

    [IntegrationTest(Description = "DeleteRecursive removes the directory and all its contents when the engine permits")]
    public void DeleteRecursive_RemovesDirectory()
    {
        var dir = "res://test_dir_delete";
        GodotDirectoryOperations.Create(dir);
        GodotFileOperations.WriteAllText($"{dir}/f.txt", "x", overwrite: true);

        GodotDirectoryOperations.DeleteRecursive(dir);

        // DeleteRecursive removes both directory contents and the container itself
        // (throwing IOException fail-fast if the container cannot be removed).
        IntegrationTestRunner.Assert(
            !GodotDirectoryOperations.Exists(dir),
            "Directory container should be removed after DeleteRecursive.");
    }

    [IntegrationTest(Description = "DeleteRecursive removes a user:// directory and all its contents when the engine permits")]
    public void DeleteRecursive_UserPath_RemovesDirectory()
    {
        var dir = "user://test_dir_delete_user";
        GodotDirectoryOperations.Create(dir);
        GodotFileOperations.WriteAllText($"{dir}/f.txt", "x", overwrite: true);
        GodotDirectoryOperations.Create($"{dir}/sub");
        GodotFileOperations.WriteAllText($"{dir}/sub/f2.txt", "x", overwrite: true);

        GodotDirectoryOperations.DeleteRecursive(dir);

        IntegrationTestRunner.Assert(
            !GodotDirectoryOperations.Exists(dir),
            "user:// directory container should be removed after DeleteRecursive.");
    }

    [IntegrationTest(Description = "DeleteRecursive on non-existent directory does not throw")]
    public void DeleteRecursive_NonExistent_DoesNotThrow()
    {
        GodotDirectoryOperations.DeleteRecursive("user://nonexistent_dir_del");
        IntegrationTestRunner.Assert(true, "DeleteRecursive on non-existent dir should not throw.");
    }

    [IntegrationTest(Description = "DeleteRecursive refuses root directories before touching any contents")]
    public void DeleteRecursive_RootPaths_ThrowsWithoutDeletingContents()
    {
        var probeFile = $"user://origo_root_guard_{Guid.NewGuid():N}.txt";
        GodotFileOperations.WriteAllText(probeFile, "keep", overwrite: true);
        try
        {
            IntegrationTestRunner.AssertThrows<InvalidOperationException>(
                () => GodotDirectoryOperations.DeleteRecursive("user://"),
                "DeleteRecursive(user://) must throw InvalidOperationException");
            IntegrationTestRunner.AssertThrows<InvalidOperationException>(
                () => GodotDirectoryOperations.DeleteRecursive("res://"),
                "DeleteRecursive(res://) must throw InvalidOperationException");
            IntegrationTestRunner.AssertThrows<InvalidOperationException>(
                () => GodotDirectoryOperations.DeleteRecursive("/"),
                "DeleteRecursive(/) must throw InvalidOperationException");
            IntegrationTestRunner.AssertThrows<InvalidOperationException>(
                () => GodotDirectoryOperations.DeleteRecursive("."),
                "DeleteRecursive(.) must throw InvalidOperationException");

            IntegrationTestRunner.Assert(
                GodotFileOperations.Exists(probeFile),
                "Probe file inside user:// must survive rejected root DeleteRecursive.");
            IntegrationTestRunner.AssertEqual(
                "keep", GodotFileOperations.ReadAllText(probeFile), "probe content");
        }
        finally
        {
            GodotFileOperations.Delete(probeFile);
        }
    }

    [IntegrationTest(Description = "DeleteRecursive removes hidden (dot-prefixed) files")]
    public void DeleteRecursive_RemovesHiddenFiles()
    {
        // The write-in-progress marker is a dot-prefixed file; a cleanup that
        // skips hidden files would leave it behind and fail strict readers.
        var dir = "user://test_dir_hidden_del";
        GodotDirectoryOperations.Create(dir);
        GodotFileOperations.WriteAllText($"{dir}/.write_in_progress", "", overwrite: true);
        GodotFileOperations.WriteAllText($"{dir}/visible.txt", "v", overwrite: true);

        GodotDirectoryOperations.DeleteRecursive(dir);

        IntegrationTestRunner.Assert(
            !GodotFileOperations.Exists($"{dir}/.write_in_progress"),
            "hidden files must be removed by DeleteRecursive");
        IntegrationTestRunner.Assert(
            !GodotFileOperations.Exists($"{dir}/visible.txt"),
            "visible files must be removed by DeleteRecursive");
    }

    [IntegrationTest(Description = "EnumerateFiles includes hidden (dot-prefixed) files")]
    public void EnumerateFiles_IncludesHiddenFiles()
    {
        var dir = "user://test_dir_hidden_enum";
        GodotDirectoryOperations.Create(dir);
        GodotFileOperations.WriteAllText($"{dir}/.hidden.txt", "h", overwrite: true);
        GodotFileOperations.WriteAllText($"{dir}/visible.txt", "v", overwrite: true);

        var files = GodotDirectoryOperations.EnumerateFiles(dir, "*", recursive: false).ToList();

        IntegrationTestRunner.AssertContains(
            "hidden.txt", string.Join(",", files),
            "hidden files must be enumerated");

        // Cleanup
        GodotDirectoryOperations.DeleteRecursive(dir);
        using var da = DirAccess.Open("user://");
        da!.Remove("test_dir_hidden_enum");
    }

    [IntegrationTest(Description = "DeleteRecursive removes a single-segment relative directory and its contents")]
    public void DeleteRecursive_SingleSegmentRelativePath_RemovesDirectory()
    {
        var dir = $"origo_single_seg_del_{System.Guid.NewGuid():N}";
        GodotDirectoryOperations.Create(dir);
        try
        {
            GodotFileOperations.WriteAllText($"{dir}/probe.txt", "ok", overwrite: true);
            GodotDirectoryOperations.DeleteRecursive(dir);

            IntegrationTestRunner.Assert(
                !GodotDirectoryOperations.Exists(dir),
                "Single-segment relative directory container should be removed after DeleteRecursive.");
        }
        finally
        {
            if (System.IO.Directory.Exists(dir))
                System.IO.Directory.Delete(dir, recursive: true);
        }
    }

    [IntegrationTest(Description = "Godot host enumerates save_x.bak/level_.. and surfaces migration error or incomplete backup without ArgumentException")]
    public void EnumerateAndRecover_DotSuffixedLegacyLevelBackup_SurfacesMigrationOrIncomplete()
    {
        var fs = new GodotFileSystem();
        var root = $"user://origo_legacy_dot_save_{Guid.NewGuid():N}";
        try
        {
            var backupDir = $"{root}/save_x.bak";
            var legacyLevelDir = $"{backupDir}/level_..";
            fs.CreateDirectory(legacyLevelDir);
            fs.WriteAllText($"{backupDir}/progress.json", "{}", overwrite: true);
            fs.WriteAllText($"{backupDir}/progress_state_machines.json", "{}", overwrite: true);

            var metaAccess = new FileMetaAccess(fs);
            var ioGateway = new DataSourceIoGateway(
                fs,
                new DataSourceIoOptions().RegisterSuffix(".json", DataSourceCodecKind.Json),
                new Dictionary<DataSourceCodecKind, IDataSourceCodec>
                {
                    [DataSourceCodecKind.Json] = new JsonDataSourceCodec()
                });
            var handle = new SaveFileHandle(metaAccess, ioGateway, fs, root);

            // Empty level_.. directory: enumeration and probe succeed without throwing
            // and treat the backup as an ordinary incomplete snapshot.
            var emptyIds = SaveStorageFacade.EnumerateSaveIds(handle);
            IntegrationTestRunner.AssertEqual(0, emptyIds.Count, "incomplete backup should not be listed");
            using var emptyProgress = SaveStorageFacade.ReadProgressNodeFromSnapshot(handle, "x");
            IntegrationTestRunner.Assert(emptyProgress is null, "empty legacy level backup should return null progress");

            // Populated level_.. directory: enumeration still stays inert, and direct
            // snapshot read surfaces the actionable migration error naming level_..
            fs.WriteAllText($"{legacyLevelDir}/snd_scene.json", "{}", overwrite: true);
            fs.WriteAllText($"{legacyLevelDir}/session.json", "{}", overwrite: true);
            fs.WriteAllText($"{legacyLevelDir}/session_state_machines.json", "{}", overwrite: true);

            var populatedIds = SaveStorageFacade.EnumerateSaveIds(handle);
            IntegrationTestRunner.AssertEqual(0, populatedIds.Count, "legacy backup should not be promoted during enumeration");

            InvalidOperationException? migrationEx = null;
            try
            {
                using var _ = SaveStorageFacade.ReadProgressNodeFromSnapshot(handle, "x");
            }
            catch (InvalidOperationException ex)
            {
                migrationEx = ex;
            }

            IntegrationTestRunner.Assert(
                migrationEx is not null,
                "Expected InvalidOperationException migration error for populated save_x.bak/level_..");
            IntegrationTestRunner.AssertContains(
                "level_..",
                migrationEx!.Message,
                "Migration error must name the offending legacy directory");
        }
        finally
        {
            fs.DeleteDirectory(root);
        }
    }
}
