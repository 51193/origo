using System;
using System.IO;
using Origo.GodotAdapter.FileSystem;
using Xunit;

namespace Origo.GodotAdapter.Tests;

public class GodotFileSystemPathTests
{
    private static string InvokeCanonicalizePath(string path) =>
        GodotPathCanonicalizer.CanonicalizePath(path);

    private static bool InvokeAreSameCaseInsensitiveFile(string canonSrc, string canonDst) =>
        GodotPathCanonicalizer.AreSameCaseInsensitiveFile(canonSrc, canonDst);

    [Fact]
    public void GodotFileSystem_CombinePath_UsesHelperRules()
    {
        var fs = new GodotFileSystem();
        var combined = fs.CombinePath("user://save", "slot_001/progress.json");
        Assert.Equal("user://save/slot_001/progress.json", combined);
    }

    [Fact]
    public void GodotFileSystem_GetParentDirectory_UsesHelperRules()
    {
        var fs = new GodotFileSystem();
        var parent = fs.GetParentDirectory("user://save/current/progress.json");
        Assert.Equal("user://save/current", parent);
    }

    [Fact]
    public void GodotFileSystem_CombinePath_NullSecondArg_ReturnsFirst()
    {
        var fs = new GodotFileSystem();
        var result = fs.CombinePath("user://base", null!);
        Assert.Equal("user://base", result);
    }

    [Theory]
    [InlineData("user://", "level_..", "user://level_..")]
    [InlineData("res://", "level_room..", "res://level_room..")]
    [InlineData("user://saves/save_x.bak", "level_..", "user://saves/save_x.bak/level_..")]
    [InlineData("/", "level_..", "/level_..")]
    [InlineData(@"C:\", "level_..", @"C:\level_..")]
    [InlineData("", "level_..", "level_..")]
    public void GodotDirectoryOperations_CombineChildName_PreservesRootsAndAllowsDotSuffixedSegments(
        string normalizedDir, string childName, string expected)
    {
        Assert.Equal(expected, GodotDirectoryOperations.CombineChildName(normalizedDir, childName));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("../escape")]
    public void GodotDirectoryOperations_CombineChildName_RejectsSeparators(string invalidChildName)
    {
        Assert.Throws<ArgumentException>(() =>
            GodotDirectoryOperations.CombineChildName("user://saves", invalidChildName));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("user://", true)]
    [InlineData("res://", true)]
    [InlineData("/", true)]
    [InlineData("C:", true)]
    [InlineData("C:/", true)]
    [InlineData(@"C:\", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData("//server/share", true)]
    [InlineData(@"\\?\C:\", true)]
    [InlineData(@"\\?\C:", true)]
    [InlineData(@"\\.\C:\", true)]
    [InlineData(@"\\?\UNC\server\share", true)]
    [InlineData(".", true)]
    [InlineData("..", true)]
    [InlineData("user://saves/..", true)]
    [InlineData("user://saves", false)]
    [InlineData(@"\\server\share\sub", false)]
    [InlineData(@"\\?\C:\origo", false)]
    [InlineData(@"\\?\UNC\server\share\sub", false)]
    [InlineData("res://origo/initial", false)]
    [InlineData("/tmp/origo", false)]
    [InlineData(@"C:\origo\saves", false)]
    [InlineData("single_segment", false)]
    public void GodotDirectoryOperations_IsRootDirectoryPath_ClassifiesRoots(string path, bool expected)
    {
        Assert.Equal(expected, GodotDirectoryOperations.IsRootDirectoryPath(path));
    }

    [Fact]
    public void GodotFileOperations_CanonicalizePath_ResolvesRelativeLeafSymlinkAgainstPhysicalAncestor()
    {
        var root = Path.Combine(Path.GetTempPath(), $"origo-canon-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var dirAB = Path.Combine(root, "a", "b");
            var dirAC = Path.Combine(root, "a", "c");
            Directory.CreateDirectory(dirAB);
            Directory.CreateDirectory(dirAC);

            var targetFile = Path.Combine(dirAC, "target.txt");
            File.WriteAllText(targetFile, "payload");

            var aliasDir = Path.Combine(root, "alias");
            var leafLink = Path.Combine(dirAB, "link.txt");
            var relDirLinkParent = Path.Combine(root, "sub");
            Directory.CreateDirectory(relDirLinkParent);
            var relDirAlias = Path.Combine(relDirLinkParent, "dir_link");

            try
            {
                Directory.CreateSymbolicLink(aliasDir, dirAB);
                File.CreateSymbolicLink(leafLink, Path.Combine("..", "c", "target.txt"));
                Directory.CreateSymbolicLink(relDirAlias, Path.Combine("..", "a", "b"));
            }
            catch (Exception ex) when (OperatingSystem.IsWindows() && ex is UnauthorizedAccessException or IOException)
            {
                return;
            }

            var expected = InvokeCanonicalizePath(targetFile);
            var viaAliasAndRelativeLeaf = InvokeCanonicalizePath(Path.Combine(aliasDir, "link.txt"));
            var viaRelativeDirAndLeaf = InvokeCanonicalizePath(Path.Combine(relDirAlias, "link.txt"));
            // Path with 'symlink/..' must resolve 'alias' -> a/b FIRST before applying '..' -> a!
            var viaSymlinkDotDot = InvokeCanonicalizePath(Path.Combine(aliasDir, "..", "c", "target.txt"));

            Assert.Equal(expected, viaAliasAndRelativeLeaf);
            Assert.Equal(expected, viaRelativeDirAndLeaf);
            Assert.Equal(expected, viaSymlinkDotDot);

            // Symlink cycle must terminate cleanly within the hop limit without throwing or hanging.
            var loopA = Path.Combine(root, "loop_a");
            var loopB = Path.Combine(root, "loop_b");
            File.CreateSymbolicLink(loopA, loopB);
            File.CreateSymbolicLink(loopB, loopA);
            var loopResult = InvokeCanonicalizePath(loopA);
            Assert.False(string.IsNullOrEmpty(loopResult));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void GodotFileOperations_AreSameCaseInsensitiveFile_HandlesAncestorCaseDifferenceAndDualDirectories()
    {
        var root = Path.Combine(Path.GetTempPath(), $"origo-case-test-{Guid.NewGuid():N}");
        var subUpper = Path.Combine(root, "Sub");
        Directory.CreateDirectory(subUpper);
        try
        {
            var fileUpper = Path.Combine(subUpper, "Data.txt");
            File.WriteAllText(fileUpper, "hello");

            var subLower = Path.Combine(root, "sub");
            var fileLower = Path.Combine(subLower, "data.txt");

            if (File.Exists(fileLower))
            {
                // Case-insensitive filesystem (macOS APFS default / Windows NTFS default):
                // ancestor directory + leaf filename case alias MUST be detected as the same file!
                Assert.True(InvokeAreSameCaseInsensitiveFile(fileUpper, fileLower));

                // Windows drive-letter case difference (C:\... vs c:\...) must also be detected.
                if (OperatingSystem.IsWindows() && fileUpper.Length >= 2 && fileUpper[1] == ':')
                {
                    var flippedDrive = (char.IsUpper(fileUpper[0])
                        ? char.ToLowerInvariant(fileUpper[0])
                        : char.ToUpperInvariant(fileUpper[0])) + fileUpper[1..];
                    Assert.True(InvokeAreSameCaseInsensitiveFile(fileUpper, flippedDrive));
                }
            }
            else
            {
                // Case-sensitive filesystem (Linux ext4 / case-sensitive APFS):
                // 1. When only Sub/Data.txt exists, non-existent sub/data.txt must NOT alias it.
                Assert.False(InvokeAreSameCaseInsensitiveFile(fileUpper, fileLower));

                // 2. When distinct Sub/Data.txt and sub/data.txt BOTH exist, they must NOT alias.
                Directory.CreateDirectory(subLower);
                File.WriteAllText(fileLower, "world");
                Assert.False(InvokeAreSameCaseInsensitiveFile(fileUpper, fileLower));
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
