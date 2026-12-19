using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Godot;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>
///     Polls the content directory and atomically applies JSON content packs.
///     Content is reloaded only; C# strategies/modules remain startup-loaded.
/// </summary>
public partial class DemoContentWatcher : Node
{
    private readonly EvolutionGameSession _session;
    private readonly string _directory;
    private double _elapsed;
    private string _lastHash = string.Empty;
    private string _failedHash = string.Empty;
    private bool _loaded;

    public DemoContentWatcher(EvolutionGameSession session)
    {
        _session = session;
        _directory = ResolveDirectory();
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_elapsed < 0.5d)
            return;
        _elapsed = 0d;
        try
        {
            ReloadIfChanged();
        }
        catch (Exception ex)
        {
            GD.PushWarning($"CONTENT_RELOAD_FAILED {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void ReloadIfChanged()
    {
        if (!TryReadContentFiles(_directory, out var files, out var texts))
            return;

        var hashBuilder = new StringBuilder();
        for (var i = 0; i < files.Length; i++)
            hashBuilder.Append(files[i]).Append('|').Append(texts[i]).Append('\n');

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hashBuilder.ToString())));
        if ((_loaded && string.Equals(hash, _lastHash, StringComparison.Ordinal))
            || string.Equals(hash, _failedHash, StringComparison.Ordinal))
            return;
        if (_session.Boxes.Count == 0)
            return;

        try
        {
            _session.SetExternalPacks(texts);
        }
        catch
        {
            _failedHash = hash;
            throw;
        }

        _lastHash = hash;
        _failedHash = string.Empty;
        _loaded = true;
        GD.Print($"CONTENT_RELOAD_OK files={files.Length} hash={hash[..12]}");
    }

    private static bool TryReadContentFiles(string directory, out string[] files, out List<string> texts)
    {
        if (directory.StartsWith("res://", StringComparison.Ordinal)
            || directory.StartsWith("user://", StringComparison.Ordinal))
        {
            using var dir = DirAccess.Open(directory);
            if (dir is null)
            {
                files = [];
                texts = [];
                return false;
            }

            var prefix = directory.EndsWith('/') ? directory : directory + "/";
            files = dir.GetFiles()
                .Where(static name => name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                .Select(name => prefix + name)
                .OrderBy(static file => file, StringComparer.Ordinal)
                .ToArray();
            texts = new List<string>(files.Length);
            foreach (var file in files)
            {
                using var handle = Godot.FileAccess.Open(file, Godot.FileAccess.ModeFlags.Read)
                    ?? throw new IOException($"Cannot read content pack '{file}': {Godot.FileAccess.GetOpenError()}");
                texts.Add(handle.GetAsText());
            }

            return true;
        }

        if (!Directory.Exists(directory))
        {
            files = [];
            texts = [];
            return false;
        }

        files = Directory.GetFiles(directory, "*.json")
            .OrderBy(static file => file, StringComparer.Ordinal)
            .ToArray();
        texts = new List<string>(files.Length);
        foreach (var file in files)
            texts.Add(File.ReadAllText(file));
        return true;
    }

    private static string ResolveDirectory()
    {
        var overrideDir = OS.GetEnvironment("ORIGO_DEMO_CONTENT_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDir))
            return overrideDir;
        return "res://Content";
    }
}
