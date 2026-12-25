using System;
using System.Collections.Generic;
using System.IO;
using Origo.GodotAdapter.FileSystem;
using Xunit;

namespace Origo.GodotAdapter.Tests;

public sealed class GodotPathCanonicalizerTests : IDisposable
{
    private readonly string _tempRoot;

    public GodotPathCanonicalizerTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"origo_path_canon_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }

    [Fact]
    public void SplitRootAndSegments_AndBuildPhysicalPath_HandleRootsSegmentsAndExtraSegment()
    {
        var samplePath = Path.Combine(_tempRoot, "alpha", "beta");
        GodotPathCanonicalizer.SplitRootAndSegments(samplePath, out var root, out var segments);

        Assert.False(string.IsNullOrEmpty(root));
        Assert.Equal("beta", segments[^1]);
        Assert.Equal("alpha", segments[^2]);

        Assert.Equal(root, GodotPathCanonicalizer.BuildPhysicalPath(root, []));
        Assert.Equal(
            Path.Combine(root, "single"),
            GodotPathCanonicalizer.BuildPhysicalPath(root, [], "single"));
        Assert.Equal(
            Path.Combine(root, "a", "b"),
            GodotPathCanonicalizer.BuildPhysicalPath(root, ["a", "b"]));
        Assert.Equal(
            Path.Combine(root, "a", "b", "c"),
            GodotPathCanonicalizer.BuildPhysicalPath(root, ["a", "b"], "c"));

        // Non-trailing-separator root branch.
        var trimmedRoot = root.TrimEnd(Path.DirectorySeparatorChar);
        if (!string.IsNullOrEmpty(trimmedRoot))
        {
            Assert.Equal(
                trimmedRoot + Path.DirectorySeparatorChar + "leaf",
                GodotPathCanonicalizer.BuildPhysicalPath(trimmedRoot, [], "leaf"));
        }
    }

    [Fact]
    public void CanonicalizePath_NormalizesDotAndDotDotSegments_AndHandlesRelativeAndInvalidPaths()
    {
        var subDir = Path.Combine(_tempRoot, "dir_a", "dir_b");
        Directory.CreateDirectory(subDir);
        var file = Path.Combine(_tempRoot, "dir_a", "target.txt");
        File.WriteAllText(file, "ok");

        var dotted = Path.Combine(_tempRoot, "dir_a", ".", "dir_b", "..", "target.txt");
        var canonFile = GodotPathCanonicalizer.CanonicalizePath(file);
        var canonDotted = GodotPathCanonicalizer.CanonicalizePath(dotted);
        Assert.Equal(canonFile, canonDotted);

        // Relative path anchored to current working directory.
        var rel = GodotPathCanonicalizer.CanonicalizePath("some_nonexistent_dir/./child/../leaf.txt");
        Assert.EndsWith(Path.Combine("some_nonexistent_dir", "leaf.txt"), rel, StringComparison.Ordinal);

        // Invalid path with NUL character falls back to backslash-normalized raw path.
        var fallback = GodotPathCanonicalizer.CanonicalizePath("bad\\path\0name");
        Assert.Equal("bad/path\0name", fallback);
    }

    [Fact]
    public void ResolveSymlinkChain_ResolvesDirectoryFileRelativeAbsoluteAndCyclicSymlinks()
    {
        if (!CanCreateSymlinks())
            return;

        var physicalDir = Path.Combine(_tempRoot, "real_parent", "real_child");
        var siblingFile = Path.Combine(_tempRoot, "real_parent", "sibling.txt");
        Directory.CreateDirectory(physicalDir);
        File.WriteAllText(siblingFile, "sibling");

        var linkHolder = Path.Combine(_tempRoot, "links");
        Directory.CreateDirectory(linkHolder);

        // Directory symlink with absolute target: links/dir_link/.. must resolve to real_parent, not links!
        var dirLink = Path.Combine(linkHolder, "dir_link");
        Directory.CreateSymbolicLink(dirLink, physicalDir);
        var viaLinkParent = Path.Combine(dirLink, "..", "sibling.txt");
        Assert.Equal(
            GodotPathCanonicalizer.CanonicalizePath(siblingFile),
            GodotPathCanonicalizer.CanonicalizePath(viaLinkParent));

        // File symlink with relative target.
        var relFileLink = Path.Combine(linkHolder, "rel_file.txt");
        File.CreateSymbolicLink(relFileLink, Path.Combine("..", "real_parent", "sibling.txt"));
        Assert.Equal(
            GodotPathCanonicalizer.CanonicalizePath(siblingFile),
            GodotPathCanonicalizer.CanonicalizePath(relFileLink));

        // Symlink cycle terminates cleanly at max hop limit without infinite loop.
        var cycleA = Path.Combine(linkHolder, "cycle_a");
        var cycleB = Path.Combine(linkHolder, "cycle_b");
        File.CreateSymbolicLink(cycleA, cycleB);
        File.CreateSymbolicLink(cycleB, cycleA);
        var cycleResult = GodotPathCanonicalizer.ResolveSymlinkChain(cycleA);
        Assert.False(string.IsNullOrEmpty(cycleResult));
    }

    [Fact]
    public void AreSameCaseInsensitiveFile_HandlesMissingIdenticalDistinctAndCaseMismatchPaths()
    {
        var dir = Path.Combine(_tempRoot, "case_dir");
        Directory.CreateDirectory(dir);
        var fileLower = Path.Combine(dir, "alpha.txt");
        var fileOther = Path.Combine(dir, "beta.txt");
        File.WriteAllText(fileLower, "a");
        File.WriteAllText(fileOther, "b");

        // Missing file returns false.
        Assert.False(GodotPathCanonicalizer.AreSameCaseInsensitiveFile(
            fileLower, Path.Combine(dir, "missing.txt")));

        // Identical path returns true.
        Assert.True(GodotPathCanonicalizer.AreSameCaseInsensitiveFile(fileLower, fileLower));

        // Distinct files return false.
        Assert.False(GodotPathCanonicalizer.AreSameCaseInsensitiveFile(fileLower, fileOther));

        // Different segment count returns false.
        var nestedDir = Path.Combine(dir, "nested");
        Directory.CreateDirectory(nestedDir);
        var nestedFile = Path.Combine(nestedDir, "alpha.txt");
        File.WriteAllText(nestedFile, "nested");
        Assert.False(GodotPathCanonicalizer.AreSameCaseInsensitiveFile(fileLower, nestedFile));

        // On case-sensitive filesystems (Linux ext4/tmpfs), creating a distinct sibling with
        // different casing must be rejected (matchCount > 1).
        var fileUpper = Path.Combine(dir, "ALPHA.TXT");
        if (!File.Exists(fileUpper))
        {
            File.WriteAllText(fileUpper, "A");
            Assert.False(GodotPathCanonicalizer.AreSameCaseInsensitiveFile(fileLower, fileUpper));
        }
        else
        {
            // On case-insensitive filesystems (Windows/macOS), single entry matches both spellings.
            Assert.True(GodotPathCanonicalizer.AreSameCaseInsensitiveFile(fileLower, fileUpper));
        }
    }

    private bool CanCreateSymlinks()
    {
        var probeTarget = Path.Combine(_tempRoot, "symlink_probe_target.txt");
        var probeLink = Path.Combine(_tempRoot, "symlink_probe_link.txt");
        File.WriteAllText(probeTarget, "probe");
        try
        {
            File.CreateSymbolicLink(probeLink, probeTarget);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
