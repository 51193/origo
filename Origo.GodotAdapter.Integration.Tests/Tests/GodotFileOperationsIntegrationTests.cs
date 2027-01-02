using System;
using System.Diagnostics;
using System.IO;
using Godot;
using Origo.GodotAdapter.FileSystem;
using Origo.GodotAdapter.Integration.Tests.Runner;

namespace Origo.GodotAdapter.Integration.Tests;

public class GodotFileOperationsIntegrationTests
{
    [IntegrationTest(Description = "ReadAllText with null path throws ArgumentException")]
    public void ReadAllText_NullPath_Throws()
    {
        IntegrationTestRunner.AssertThrows<System.ArgumentException>(
            () => GodotFileOperations.ReadAllText(null!),
            "ReadAllText(null) should throw ArgumentException");
    }

    [IntegrationTest(Description = "ReadAllText with whitespace path throws ArgumentException")]
    public void ReadAllText_WhitespacePath_Throws()
    {
        IntegrationTestRunner.AssertThrows<System.ArgumentException>(
            () => GodotFileOperations.ReadAllText("   "),
            "ReadAllText(whitespace) should throw ArgumentException");
    }

    [IntegrationTest(Description = "ReadAllText for non-existent file throws FileNotFoundException")]
    public void ReadAllText_FileNotFound_Throws()
    {
        IntegrationTestRunner.AssertThrows<System.IO.FileNotFoundException>(
            () => GodotFileOperations.ReadAllText("user://nonexistent_read_file.dat"),
            "ReadAllText(nonexistent) should throw FileNotFoundException");
    }

    [IntegrationTest(Description = "WriteAllText with overwrite=false when file exists throws IOException")]
    public void WriteAllText_NoOverwrite_ExistingFile_Throws()
    {
        var path = "user://test_no_overwrite.txt";
        GodotFileOperations.WriteAllText(path, "first", overwrite: true);

        try
        {
            IntegrationTestRunner.AssertThrows<IOException>(
                () => GodotFileOperations.WriteAllText(path, "second", overwrite: false),
                "WriteAllText(overwrite=false) on existing file should throw IOException");
        }
        finally
        {
            GodotFileOperations.Delete(path);
        }
    }

    [IntegrationTest(Description = "Copy with missing source throws FileNotFoundException")]
    public void Copy_SourceMissing_Throws()
    {
        IntegrationTestRunner.AssertThrows<System.IO.FileNotFoundException>(
            () => GodotFileOperations.Copy("user://nonexistent_src.dat", "user://nonexistent_dst.dat", overwrite: true),
            "Copy(missing source) should throw FileNotFoundException");
    }

    [IntegrationTest(Description = "Write and Exists round-trip works correctly")]
    public void Write_And_Exists_RoundTrip()
    {
        var path = "user://test_exists_ops.txt";
        GodotFileOperations.WriteAllText(path, "data", overwrite: true);

        IntegrationTestRunner.Assert(
            GodotFileOperations.Exists(path),
            "File should exist after write.");

        GodotFileOperations.Delete(path);
        IntegrationTestRunner.Assert(
            !GodotFileOperations.Exists(path),
            "File should not exist after delete.");
    }

    [IntegrationTest(Description = "WriteAllText creates missing parent directories for nested paths")]
    public void WriteAllText_NestedPath_CreatesParents()
    {
        var path = "user://origo_nested_write_probe/a/b/test.txt";
        GodotFileOperations.WriteAllText(path, "nested", overwrite: true);

        try
        {
            IntegrationTestRunner.Assert(
                GodotFileOperations.Exists(path),
                "Nested file should exist after write.");
            IntegrationTestRunner.AssertEqual(
                "nested", GodotFileOperations.ReadAllText(path), "nested content");
        }
        finally
        {
            GodotDirectoryOperations.DeleteRecursive("user://origo_nested_write_probe");
        }
    }

    [IntegrationTest(Description = "Copy duplicates file content")]
    public void Copy_DuplicatesContent()
    {
        var src = "user://test_copy_src.txt";
        var dst = "user://test_copy_dst.txt";
        var content = "copy me";

        GodotFileOperations.WriteAllText(src, content, overwrite: true);
        GodotFileOperations.Copy(src, dst, overwrite: true);

        IntegrationTestRunner.AssertEqual(content, GodotFileOperations.ReadAllText(dst), "copied content");

        GodotFileOperations.Delete(src);
        GodotFileOperations.Delete(dst);
    }

    [IntegrationTest(Description = "Copy with identical source and destination preserves content instead of self-truncating")]
    public void Copy_SamePathOverwrite_PreservesContent()
    {
        var path = "user://test_copy_same_path.txt";
        var content = "preserve me verbatim";
        GodotFileOperations.WriteAllText(path, content, overwrite: true);

        try
        {
            GodotFileOperations.Copy(path, path, overwrite: true);
            IntegrationTestRunner.AssertEqual(content, GodotFileOperations.ReadAllText(path), "same-path copy content");
        }
        finally
        {
            if (GodotFileOperations.Exists(path))
                GodotFileOperations.Delete(path);
        }
    }

    [IntegrationTest(Description = "Copy across normalized ./ and symlinked-ancestor relative symlink aliases preserves content")]
    public void Copy_AliasedNormalizedAndSymlinkPaths_PreservesContent()
    {
        var baseRes = "user://test_copy_alias_probe";
        var baseGlobal = ProjectSettings.GlobalizePath(baseRes);
        var targetRes = $"{baseRes}/a/c/target.txt";
        var dotAliasRes = $"{baseRes}/a/c/./target.txt";
        var content = "preserve alias content verbatim";

        var dirAB = Path.Combine(baseGlobal, "a", "b");
        var aliasDir = Path.Combine(baseGlobal, "alias");
        var leafLink = Path.Combine(dirAB, "link.txt");

        GodotFileOperations.WriteAllText(targetRes, content, overwrite: true);
        try
        {
            // 1. Different literal string resolving to the same normalized file (bypasses ordinal fast path).
            GodotFileOperations.Copy(targetRes, dotAliasRes, overwrite: true);
            IntegrationTestRunner.AssertEqual(content, GodotFileOperations.ReadAllText(targetRes), "dot-alias copy content");

            // 2. Symlinked ancestor directory + relative '..' leaf symlink pointing at the same target.
            Directory.CreateDirectory(dirAB);
            var createdSymlinks = false;
            try
            {
                Directory.CreateSymbolicLink(aliasDir, dirAB);
                File.CreateSymbolicLink(leafLink, Path.Combine("..", "c", "target.txt"));
                createdSymlinks = true;
            }
            catch (System.Exception ex) when (System.OperatingSystem.IsWindows()
                                              && ex is System.UnauthorizedAccessException or IOException)
            {
                // Symlink creation may require Developer Mode on Windows; normalized path check above still ran.
            }

            if (createdSymlinks)
            {
                GodotFileOperations.Copy($"{baseRes}/alias/link.txt", targetRes, overwrite: true);
                IntegrationTestRunner.AssertEqual(
                    content, GodotFileOperations.ReadAllText(targetRes), "symlink-alias copy content");

                GodotFileOperations.Copy($"{baseRes}/alias/../c/target.txt", targetRes, overwrite: true);
                IntegrationTestRunner.AssertEqual(
                    content, GodotFileOperations.ReadAllText(targetRes), "symlink-dotdot copy content");
            }
        }
        finally
        {
            if (File.Exists(leafLink) || new FileInfo(leafLink).LinkTarget is not null)
                File.Delete(leafLink);
            if (Directory.Exists(aliasDir) || new DirectoryInfo(aliasDir).LinkTarget is not null)
                Directory.Delete(aliasDir);
            if (GodotDirectoryOperations.Exists(baseRes))
                GodotDirectoryOperations.DeleteRecursive(baseRes);
        }
    }

    [IntegrationTest(Description = "Copy across case-variant ancestor and filename preserves content on case-insensitive FS and copies distinctly on case-sensitive FS")]
    public void Copy_CaseVariantAncestorPath_PreservesOrCopiesWithoutTruncation()
    {
        var baseRes = "user://test_copy_case_probe";
        var upperRes = $"{baseRes}/Sub/Data.txt";
        var lowerRes = $"{baseRes}/sub/data.txt";
        var upperContent = "upper case payload";

        GodotFileOperations.WriteAllText(upperRes, upperContent, overwrite: true);
        try
        {
            if (GodotFileOperations.Exists(lowerRes))
            {
                // Case-insensitive volume (macOS APFS / Windows NTFS): must not self-truncate.
                GodotFileOperations.Copy(upperRes, lowerRes, overwrite: true);
                IntegrationTestRunner.AssertEqual(
                    upperContent, GodotFileOperations.ReadAllText(upperRes), "case-alias preserved content");
            }
            else
            {
                // Case-sensitive volume (Linux / case-sensitive APFS): distinct sibling directories copy normally.
                GodotFileOperations.Copy(upperRes, lowerRes, overwrite: true);
                IntegrationTestRunner.AssertEqual(
                    upperContent, GodotFileOperations.ReadAllText(lowerRes), "case-sensitive copied content");

                GodotFileOperations.WriteAllText(lowerRes, "different lower", overwrite: true);
                GodotFileOperations.Copy(upperRes, lowerRes, overwrite: true);
                IntegrationTestRunner.AssertEqual(
                    upperContent, GodotFileOperations.ReadAllText(lowerRes), "case-sensitive overwrite content");
            }
        }
        finally
        {
            if (GodotDirectoryOperations.Exists(baseRes))
                GodotDirectoryOperations.DeleteRecursive(baseRes);
        }
    }

    [IntegrationTest(Description = "Copy across POSIX hardlink aliases preserves both source and destination content without self-truncation")]
    public void Copy_PosixHardlinkAlias_PreservesContent()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
            return;

        var baseRes = $"user://test_copy_hardlink_{Guid.NewGuid():N}";
        var srcRes = $"{baseRes}/src.txt";
        var dstRes = $"{baseRes}/dst_hardlink.txt";
        var content = "hardlink payload must not be truncated";

        GodotFileOperations.WriteAllText(srcRes, content, overwrite: true);
        try
        {
            var srcGlobal = ProjectSettings.GlobalizePath(srcRes);
            var dstGlobal = ProjectSettings.GlobalizePath(dstRes);
            var psi = new ProcessStartInfo("ln") { UseShellExecute = false };
            psi.ArgumentList.Add(srcGlobal);
            psi.ArgumentList.Add(dstGlobal);
            using var proc = Process.Start(psi)!;
            proc.WaitForExit();
            IntegrationTestRunner.AssertEqual(
                0,
                proc.ExitCode,
                "POSIX hardlink creation should succeed");

            GodotFileOperations.Copy(srcRes, dstRes, overwrite: true);

            IntegrationTestRunner.AssertEqual(content, GodotFileOperations.ReadAllText(srcRes), "source content after hardlink copy");
            IntegrationTestRunner.AssertEqual(content, GodotFileOperations.ReadAllText(dstRes), "destination content after hardlink copy");
        }
        finally
        {
            if (GodotDirectoryOperations.Exists(baseRes))
                GodotDirectoryOperations.DeleteRecursive(baseRes);
        }
    }
}
