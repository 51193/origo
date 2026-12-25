using System;
using System.Collections.Generic;
using System.IO;
using Origo.Core.Abstractions.FileSystem;

namespace Origo.Core.Tests;

internal sealed class HookFileSystem(
    MemoryFileSystem inner,
    Action<string, string>? onCopy = null,
    Action<string>? onDeleteDirectory = null,
    Action<string, string>? onRename = null,
    Action<string>? onWriteAllText = null,
    Action<string>? onDelete = null) : IFileSystem
{
    public static HookFileSystem RequireParentDirectories(MemoryFileSystem inner) =>
        new(inner, onWriteAllText: path =>
        {
            var parent = inner.GetParentDirectory(path);
            if (!string.IsNullOrEmpty(parent) && !inner.DirectoryExists(parent))
                throw new DirectoryNotFoundException($"Parent directory does not exist: '{parent}'.");
        });
    public bool FileExists(string path) => inner.FileExists(path);
    public bool DirectoryExists(string path) => inner.DirectoryExists(path);
    public string ReadAllText(string path) => inner.ReadAllText(path);

    public void WriteAllText(string path, string content, bool overwrite)
    {
        onWriteAllText?.Invoke(path);
        inner.WriteAllText(path, content, overwrite);
    }

    public void Copy(string sourcePath, string destinationPath, bool overwrite)
    {
        onCopy?.Invoke(sourcePath, destinationPath);
        inner.Copy(sourcePath, destinationPath, overwrite);
    }

    public IEnumerable<string> EnumerateFiles(string directoryPath, string searchPattern, bool recursive) =>
        inner.EnumerateFiles(directoryPath, searchPattern, recursive);

    public void CreateDirectory(string directoryPath) => inner.CreateDirectory(directoryPath);

    public void Delete(string path)
    {
        onDelete?.Invoke(path);
        inner.Delete(path);
    }

    public string CombinePath(string basePath, string relativePath) => inner.CombinePath(basePath, relativePath);
    public string GetParentDirectory(string path) => inner.GetParentDirectory(path);

    public IEnumerable<string> EnumerateDirectories(string directoryPath) =>
        inner.EnumerateDirectories(directoryPath);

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
