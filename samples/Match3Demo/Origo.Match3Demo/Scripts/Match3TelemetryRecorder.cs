using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     Persists every <see cref="Match3Telemetry" /> behavioral event into line-delimited
///     JSON (<c>.jsonl</c>) logs under Godot's <c>user://match3_demo_telemetry/</c> directory
///     (plus a workspace-local mirror under <c>samples/Match3Demo/.telemetry/</c> when present)
///     for offline funnel and balance analysis via <c>samples/Match3Demo/tools/analyze_telemetry.py</c>.
/// </summary>
public partial class Match3TelemetryRecorder : Node
{
    private readonly List<StreamWriter> _writers = [];
    private readonly List<string> _paths = [];
    private long _writtenCount;

    /// <summary>Primary active JSONL telemetry file path, or empty when disabled.</summary>
    public static string ActiveLogPath { get; private set; } = string.Empty;

    /// <summary>Total telemetry events written during the current process session.</summary>
    public static long EventsWritten { get; private set; }

    /// <inheritdoc />
    public override void _Ready()
    {
        var forceEnable = string.Equals(OS.GetEnvironment("ORIGO_MATCH3_TELEMETRY"), "1", StringComparison.Ordinal);
#if !DEBUG
        if (!forceEnable)
            return;
#endif
        var isSmoke = string.Equals(OS.GetEnvironment("ORIGO_MATCH3_SMOKE"), "1", StringComparison.Ordinal);
        var isVisualAudit = !string.IsNullOrWhiteSpace(OS.GetEnvironment("ORIGO_MATCH3_VISUAL_AUDIT_DIR"));
        var isHeadless = DisplayServer.GetName() == "headless";
        var isWeb = OS.HasFeature("web");
        if ((isSmoke || isVisualAudit || isHeadless || isWeb) && !forceEnable)
            return;

        OpenLogWriters();
        if (_writers.Count > 0)
        {
            Match3Telemetry.EventEmitted += OnTelemetryEvent;
            ActiveLogPath = _paths[0];
            GD.Print($"[Match3Telemetry] Recording behavioral telemetry to: {string.Join(" | ", _paths)}");
        }
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        Match3Telemetry.EventEmitted -= OnTelemetryEvent;
        foreach (var writer in _writers)
        {
            try
            {
                writer.Flush();
                writer.Dispose();
            }
            catch (IOException)
            {
                // Ignore best-effort shutdown flush error.
            }
        }

        _writers.Clear();
        _paths.Clear();
    }

    private void OpenLogWriters()
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        var fileName = $"session_{stamp}_{Guid.NewGuid().ToString("N")[..6]}.jsonl";
        var targetDirs = new List<string>();

        var customDir = OS.GetEnvironment("ORIGO_MATCH3_TELEMETRY_DIR");
        if (!string.IsNullOrWhiteSpace(customDir))
            targetDirs.Add(customDir);

        var userDir = ProjectSettings.GlobalizePath("user://match3_demo_telemetry");
        if (!string.IsNullOrWhiteSpace(userDir))
            targetDirs.Add(userDir);

        // Mirror into workspace samples/Match3Demo/.telemetry when running from source checkout for 1-command analysis.
        var projectDir = ProjectSettings.GlobalizePath("res://");
        if (!string.IsNullOrWhiteSpace(projectDir))
        {
            var parent = Directory.GetParent(projectDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (parent is not null && Directory.Exists(Path.Combine(parent.FullName, "tools")))
                targetDirs.Add(Path.Combine(parent.FullName, ".telemetry"));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in targetDirs)
        {
            var fullDir = Path.GetFullPath(dir);
            if (!seen.Add(fullDir))
                continue;
            try
            {
                Directory.CreateDirectory(fullDir);
                var filePath = Path.Combine(fullDir, fileName);
                var stream = new FileStream(filePath, FileMode.Create, System.IO.FileAccess.Write, FileShare.ReadWrite);
                var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
                {
                    AutoFlush = true
                };
                _writers.Add(writer);
                _paths.Add(filePath);
            }
            catch (IOException ex)
            {
                GD.PushWarning($"[Match3Telemetry] Could not open telemetry log in '{fullDir}': {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                GD.PushWarning($"[Match3Telemetry] Access denied for telemetry dir '{fullDir}': {ex.Message}");
            }
        }
    }

    private void OnTelemetryEvent(Match3TelemetryEvent ev)
    {
        var line = Match3Telemetry.SerializeLine(ev);
        foreach (var writer in _writers)
        {
            try
            {
                writer.WriteLine(line);
            }
            catch (IOException)
            {
                // Keep gameplay uninterrupted if disk write fails.
            }
        }

        _writtenCount++;
        EventsWritten = _writtenCount;
    }
}
