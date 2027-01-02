# FileSystem

> [↑ Back to Origo.GodotAdapter](../README.md) · [↔ Core abstraction: Abstractions/FileSystem](../../Origo.Core.Contracts/Abstractions/FileSystem/README.md)

## Overview

The Godot implementation of the `IFileSystem` interface. Built on Godot's `FileAccess` and `DirAccess` APIs, supporting both `res://` (read-only project resources) and `user://` (writable user data) virtual path schemes. All path operations are implemented in this layer, correctly handling Godot virtual path semantics.

## Files

| File | Responsibility |
|------|------|
| `GodotFileSystem.cs` | Godot implementation of `IFileSystem`, delegating to segmented static classes |
| `GodotFileOperations.cs` | File-level operations: Exists/ReadAllText/WriteAllText/Copy/Delete |
| `GodotDirectoryOperations.cs` | Directory-level operations: Exists/Create/EnumerateFiles/EnumerateDirectories/Rename/DeleteRecursive (path operations directly call `Origo.Core.Utility.PathUtility`) |

## Module Details

### GodotFileSystem

A thin facade that delegates all `IFileSystem` methods to the appropriate static utility classes. For example, `Exists` → `GodotFileOperations.Exists`, `DirectoryExists` → `GodotDirectoryOperations.Exists`.

### GodotFileOperations

- **ReadAllText**: `FileAccess.Open(path, Read)` → `GetAsText()`
- **WriteAllText**: ensures the parent directory exists (`DirAccess.MakeDirRecursiveAbsolute`) before `FileAccess.Open(path, Write)` → `StoreString(content)`; nested-path writes match the in-memory file-system double
- **Copy**: streaming 64 KB byte copies (`GetBuffer` / `StoreBuffer`) staged into a sibling temporary file and atomically moved into place after closing the source handle (with explicit EOF, error, and `Flush()` checks), preventing POSIX hardlink self-truncation and half-written destinations on failure
- **Delete**: `DirAccess.RemoveAbsolute(path)`

### GodotDirectoryOperations

- **Create**: `DirAccess.MakeDirRecursiveAbsolute`
- **EnumerateFiles / EnumerateDirectories**: Supports `*pattern` suffix filtering and recursive mode, including hidden (dot-prefixed) files such as the `.write_in_progress` marker. Enumerated child names are joined onto the normalized parent directory via `CombineChildName` (trusted single-segment join that rejects separators and preserves `user://`/`res://`, POSIX, and drive roots) so legacy dot-suffixed directory names such as `level_..` can be enumerated without re-validating them as untrusted relative paths, while `GodotFileSystem.CombinePath` retains `PathUtility.Combine`'s traversal guard for caller-supplied relative paths
- **DeleteRecursive**: Rejects root directory paths (`user://`, `res://`, `/`, drive roots, `.`, `..`) fail-fast before touching any contents; unlinks symlink directories without recursing into symlink targets, recursively clears regular directory contents (including hidden files), then removes the empty container via parent handle → `DirAccess.RemoveAbsolute` → `Directory.Delete(osPath, recursive: false)`, throwing `IOException` fail-fast if the container still exists
- **Rename**: Opens the parent directory then calls `DirAccess.Rename`

## Design Decisions

### Why file operations are split into File/Directory

A single `GodotFileSystem` class containing all implementation details would be too long (expected 200+ lines). Splitting into two static classes by file vs. directory operations reduces navigation cost. Path handling logic resides in `Origo.Core.Utility.PathUtility`; `GodotFileSystem` and `GodotDirectoryOperations` call it directly without an intermediate wrapper layer.

### Why Rename is not implemented with FileAccess

Godot directory rename/move operations require opening the target's parent directory, then executing `DirAccess.Rename` on the full path. File-level rename also requires directory operations under the hood, hence it resides in `GodotDirectoryOperations`.

### Why Copy uses streaming byte chunks

`GodotFileOperations.Copy` streams 64 KB chunks via `GetBuffer` / `StoreBuffer` rather than loading entire files as UTF-8 text. That preserves arbitrary binary payloads (including non-UTF-8 files in `extra/`), keeps peak memory bounded, and checks both `GetError()` and `Flush()` fail-fast.

### Why DeleteRecursive Fails Fast on Container Removal

A leftover empty container (such as a stale `.bak` slot on Windows or a failed `current/` cleanup) breaks subsequent atomic snapshot renames in `SaveAtomicWriter`. `DeleteRecursive` therefore removes the container through the parent `DirAccess` handle first, falls back to `DirAccess.RemoveAbsolute` and `System.IO.Directory.Delete(osPath, recursive: false)` (never recursing across symlinks), and throws `IOException` if the directory still exists instead of silently leaving stale state behind.

---
[↑ Back to Origo.GodotAdapter](../README.md)
