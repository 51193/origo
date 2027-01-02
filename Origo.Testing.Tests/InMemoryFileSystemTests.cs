using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Origo.Testing.Tests;

public class InMemoryFileSystemTests
{
    [Fact]
    public void SeedReadWriteCopyDelete_WorkDeterministically()
    {
        var fs = new InMemoryFileSystem();
        Assert.False(fs.FileExists("test://a/b.txt"));
        Assert.False(fs.DirectoryExists("test://a"));

        fs.SeedFile("test://a\\b.txt", "hello");
        Assert.True(fs.FileExists("test://a/b.txt"));
        Assert.True(fs.DirectoryExists("test://a"));
        Assert.Equal("hello", fs.ReadAllText("test://a/b.txt"));
        Assert.Equal(["test://a/b.txt"], fs.SnapshotFilePaths());

        Assert.Throws<IOException>(() => fs.WriteAllText("test://a/b.txt", "dup", overwrite: false));
        fs.WriteAllText("test://a/b.txt", "updated", overwrite: true);
        Assert.Equal("updated", fs.ReadAllText("test://a/b.txt"));

        fs.Copy("test://a/b.txt", "test://a/c.txt", overwrite: false);
        Assert.Equal("updated", fs.ReadAllText("test://a/c.txt"));
        Assert.Throws<IOException>(() => fs.Copy("test://a/b.txt", "test://a/c.txt", overwrite: false));
        Assert.Throws<FileNotFoundException>(() => fs.Copy("test://missing.txt", "test://x.txt", overwrite: true));
        Assert.Throws<FileNotFoundException>(() => fs.ReadAllText("test://missing.txt"));

        fs.Delete("test://a/c.txt");
        Assert.False(fs.FileExists("test://a/c.txt"));
    }

    [Fact]
    public void DirectoryAndEnumerationOperations_HandleNestingAndPatterns()
    {
        var fs = new InMemoryFileSystem();
        fs.CreateDirectory("test://empty");
        fs.CreateDirectory("");
        fs.SeedFile("test://root/one.json", "1");
        fs.SeedFile("test://root/sub/two.json", "2");
        fs.SeedFile("test://root/sub/three.txt", "3");

        Assert.True(fs.DirectoryExists("test://empty"));
        Assert.Equal("test://root/sub", fs.CombinePath("test://root/", "sub"));
        Assert.Equal("test://root/sub", fs.CombinePath("test://root", "/sub"));
        Assert.Equal("sub", fs.CombinePath("", "/sub"));
        Assert.Equal("test://root", fs.CombinePath("test://root/", ""));
        Assert.Equal("test://root", fs.GetParentDirectory("test://root/one.json"));
        Assert.Equal(string.Empty, fs.GetParentDirectory("single"));
        Assert.Throws<ArgumentNullException>(() => fs.EnumerateFiles(null!, "*", recursive: false));
        Assert.Throws<ArgumentNullException>(() => fs.EnumerateFiles("test://root", null!, recursive: false));

        var topJson = fs.EnumerateFiles("test://root", "*.json", recursive: false).ToArray();
        Assert.Equal(["test://root/one.json"], topJson);

        var allJson = fs.EnumerateFiles("test://root", "*.json", recursive: true).OrderBy(x => x).ToArray();
        Assert.Equal(["test://root/one.json", "test://root/sub/two.json"], allJson);

        var allFiles = fs.EnumerateFiles("test://root", "*", recursive: true).OrderBy(x => x).ToArray();
        Assert.Equal(3, allFiles.Length);

        var dirs = fs.EnumerateDirectories("test://root").ToArray();
        Assert.Equal(["test://root/sub"], dirs);

        fs.DeleteDirectory("test://root/sub");
        Assert.False(fs.DirectoryExists("test://root/sub"));
        Assert.False(fs.FileExists("test://root/sub/two.json"));
        Assert.True(fs.FileExists("test://root/one.json"));
    }

    [Fact]
    public void Rename_MovesFilesAndDirectories_AndRejectsInvalidTargets()
    {
        var fs = new InMemoryFileSystem();
        fs.SeedFile("test://dir/a.txt", "A");
        fs.SeedFile("test://dir/nested/b.txt", "B");
        fs.CreateDirectory("test://dir/empty_child");

        fs.Rename("test://dir/a.txt", "test://dir/a.txt");
        Assert.True(fs.FileExists("test://dir/a.txt"));

        fs.Rename("test://dir/a.txt", "test://dir/a_renamed.txt");
        Assert.False(fs.FileExists("test://dir/a.txt"));
        Assert.Equal("A", fs.ReadAllText("test://dir/a_renamed.txt"));

        Assert.Throws<FileNotFoundException>(() => fs.Rename("test://nope", "test://dest"));
        Assert.Throws<IOException>(() => fs.Rename("test://dir/a_renamed.txt", "test://dir/nested/b.txt"));
        Assert.Throws<IOException>(() => fs.Rename("test://dir", "test://dir/child_dest"));

        fs.Rename("test://dir", "test://moved");
        Assert.False(fs.DirectoryExists("test://dir"));
        Assert.True(fs.DirectoryExists("test://moved/empty_child"));
        Assert.Equal("A", fs.ReadAllText("test://moved/a_renamed.txt"));
        Assert.Equal("B", fs.ReadAllText("test://moved/nested/b.txt"));
    }

    [Fact]
    public void SchemeRootPaths_PreserveDoubleSlashAndRejectTraversal()
    {
        var fs = new InMemoryFileSystem();
        Assert.Equal("test://entry.json", fs.CombinePath("test://", "entry.json"));
        Assert.Equal("test://", fs.GetParentDirectory("test://entry.json"));
        Assert.Throws<InvalidOperationException>(() => fs.GetParentDirectory("test://"));
        Assert.Throws<ArgumentException>(() => fs.CombinePath("test://root", "../escape.json"));

        fs.SeedFile("test://entry.json", "{}");
        fs.SeedFile("/posix_file.txt", "p");
        Assert.True(fs.DirectoryExists("test://"));
        Assert.False(fs.DirectoryExists("test:/"));
        Assert.False(fs.DirectoryExists("test:"));
        Assert.False(fs.DirectoryExists(""));
        Assert.Equal(["test://entry.json"], [.. fs.EnumerateFiles("test://", "*.json", recursive: false)]);

        fs.Rename("test://", "backup://root_copy");
        Assert.True(fs.FileExists("backup://root_copy/entry.json"));
        fs.Rename("backup://root_copy", "restored://");
        Assert.True(fs.FileExists("restored://entry.json"));
    }
}
