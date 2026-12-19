using System;
using Origo.Core.Utility;
using Xunit;

namespace Origo.Core.Tests;

public class PathUtilityTests
{
    [Theory]
    [InlineData("/path/to/dir/", "/path/to/dir")]
    [InlineData("/path/to/dir", "/path/to/dir")]
    [InlineData("no-trailing-slash", "no-trailing-slash")]
    [InlineData("", "")]
    public void NormalizeDirectoryPath_StripsTrailingSlashes(string input, string expected) => Assert.Equal(expected, PathUtility.NormalizeDirectoryPath(input));

    [Theory]
    [InlineData("*.json", ".json")]
    [InlineData("*.cs", ".cs")]
    [InlineData("*", "")]
    public void ExtractGlobSuffix_ReturnsSuffix(string pattern, string expected) => Assert.Equal(expected, PathUtility.ExtractGlobSuffix(pattern));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("file.json")]
    [InlineData("some*thing")]
    public void ExtractGlobSuffix_ReturnsNull_WhenNoGlob(string? pattern) => Assert.Null(PathUtility.ExtractGlobSuffix(pattern!));

    [Fact]
    public void Combine_EmptyBase_ReturnsRelative()
    {
        Assert.Equal("relative", PathUtility.Combine("", "relative"));
    }

    [Fact]
    public void Combine_NullBase_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => PathUtility.Combine(null!, "relative"));
    }

    [Fact]
    public void Combine_NullOrEmptyRelative_ReturnsBase()
    {
        Assert.Equal("/base", PathUtility.Combine("/base", ""));
        Assert.Equal("/base", PathUtility.Combine("/base", null!));
    }

    [Fact]
    public void Combine_JoinsPaths()
    {
        Assert.Equal("/base/sub", PathUtility.Combine("/base", "sub"));
        Assert.Equal("/base/sub", PathUtility.Combine("/base/", "/sub"));
        Assert.Equal("/base/sub", PathUtility.Combine("/base/", "sub"));
    }

    [Theory]
    [InlineData("../etc/passwd")]
    [InlineData("..\\some")]
    [InlineData("foo/../bar")]
    public void Combine_RejectsPathTraversal(string relative) => Assert.Throws<ArgumentException>(() => PathUtility.Combine("/base", relative));

    [Theory]
    [InlineData("../etc/passwd")]
    [InlineData("..\\some")]
    public void Combine_EmptyBase_RejectsTraversal(string relative) =>
        Assert.Throws<ArgumentException>(() => PathUtility.Combine("", relative));

    [Theory]
    [InlineData("../etc/passwd")]
    [InlineData("..\\some")]
    public void Combine_SchemeRootBase_RejectsTraversal(string relative) =>
        Assert.Throws<ArgumentException>(() => PathUtility.Combine("user://", relative));

    [Fact]
    public void GetParentDirectory_ReturnsParent()
    {
        Assert.Equal("/base", PathUtility.GetParentDirectory("/base/sub"));
        Assert.Equal("/base", PathUtility.GetParentDirectory("/base/sub/"));
        Assert.Equal("/a/b", PathUtility.GetParentDirectory("/a/b/c"));
    }

    [Fact]
    public void GetParentDirectory_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, PathUtility.GetParentDirectory(""));
        Assert.Equal(string.Empty, PathUtility.GetParentDirectory(null!));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("C:")]
    [InlineData("C:\\")]
    [InlineData("C:/")]
    public void GetParentDirectory_AtRoot_Throws(string path) => Assert.Throws<InvalidOperationException>(() => PathUtility.GetParentDirectory(path));

    [Theory]
    [InlineData("/root", "/")]
    [InlineData("/root/", "/")]
    [InlineData("C:\\foo", "C:\\")]
    [InlineData("C:/foo", "C:/")]
    [InlineData("C://foo", "C:/")]
    [InlineData("user:////a", "user://")]
    [InlineData("user:////a/b", "user://a")]
    public void GetParentDirectory_DirectChildOfRoot_ReturnsRoot(string path, string expected) =>
        Assert.Equal(expected, PathUtility.GetParentDirectory(path));

    [Fact]
    public void GetParentDirectory_SingleSegment_ReturnsEmpty() => Assert.Equal(string.Empty, PathUtility.GetParentDirectory("file.txt"));

    // ── Scheme roots ("user://" / "res://") ──────────────────────────

    [Fact]
    public void NormalizeDirectoryPath_SchemeRoot_IsPreserved()
    {
        Assert.Equal("user://", PathUtility.NormalizeDirectoryPath("user://"));
        Assert.Equal("res://", PathUtility.NormalizeDirectoryPath("res://"));
        Assert.Equal("user://", PathUtility.NormalizeDirectoryPath("user:///"));
        Assert.Equal("res://", PathUtility.NormalizeDirectoryPath("res:////"));
    }

    [Fact]
    public void NormalizeDirectoryPath_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => PathUtility.NormalizeDirectoryPath(null!));
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("\\", "\\")]
    [InlineData("C:\\", "C:\\")]
    [InlineData("C:/", "C:/")]
    public void NormalizeDirectoryPath_PlainFilesystemRoot_IsPreserved(string input, string expected)
    {
        // Trimming a root to "" or "C:" would change an absolute directory into
        // "no base" or a drive-relative path when the result is combined.
        Assert.Equal(expected, PathUtility.NormalizeDirectoryPath(input));
    }

    [Fact]
    public void NormalizeDirectoryPath_RootCombinesAsAbsoluteBase()
    {
        var normalizedRoot = PathUtility.NormalizeDirectoryPath("/");
        Assert.Equal("/sub", PathUtility.Combine(normalizedRoot, "sub"));
    }

    [Fact]
    public void NormalizeDirectoryPath_SchemePath_TrimsTrailingSlash()
    {
        Assert.Equal("user://dir", PathUtility.NormalizeDirectoryPath("user://dir/"));
    }

    [Fact]
    public void Combine_SchemeRootBase_KeepsDoubleSlash()
    {
        Assert.Equal("user://x", PathUtility.Combine("user://", "x"));
        Assert.Equal("user://x", PathUtility.Combine("user://", "/x"));
        Assert.Equal("user://dir/x", PathUtility.Combine("user://dir", "x"));
        Assert.Equal("user://x", PathUtility.Combine("user:///", "x"));
    }

    [Fact]
    public void GetParentDirectory_SchemeFile_ReturnsSchemeRoot()
    {
        Assert.Equal("user://", PathUtility.GetParentDirectory("user://foo.map"));
        Assert.Equal("res://levels", PathUtility.GetParentDirectory("res://levels/main.json"));
    }

    [Fact]
    public void GetParentDirectory_SchemeRoot_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => PathUtility.GetParentDirectory("user://"));
        Assert.Throws<InvalidOperationException>(() => PathUtility.GetParentDirectory("res://"));
    }

    [Fact]
    public void GetParentDirectory_BackslashPath_ReturnsParent()
    {
        Assert.Equal(@"C:\base", PathUtility.GetParentDirectory(@"C:\base\sub"));
    }
}
