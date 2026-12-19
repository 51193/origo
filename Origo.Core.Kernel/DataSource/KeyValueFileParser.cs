using System;
using System.Collections.Generic;
using System.IO;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Logging;

namespace Origo.Core.DataSource;

/// <summary>
///     Parses line-based <c>key: value</c> text (ignoring blank lines and <c>#</c> comment lines).
///     Malformed lines and empty keys throw; empty values are valid.
/// </summary>
internal static class KeyValueFileParser
{
    public static Dictionary<string, string> Parse(string? content, string sourceName, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (content is null)
            return result;

        // Strip a leading UTF-8 BOM (U+FEFF): .NET's char.IsWhiteSpace('\uFEFF')
        // is false, so an unstripped BOM would prefix the first key and could
        // hide reserved keys such as origo.format_version.
        if (content.Length > 0 && content[0] == '\uFEFF')
            content = content[1..];

        if (string.IsNullOrWhiteSpace(content))
            return result;

        using var reader = new StringReader(content);
        var lineNumber = 0;
        while (reader.ReadLine() is { } rawLine)
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            ProcessLine(line, lineNumber, sourceName, logger, result);
        }

        return result;
    }

    private static void ProcessLine(
        string line,
        int lineNumber,
        string sourceName,
        ILogger logger,
        Dictionary<string, string> result)
    {
        var parts = line.Split(':', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
            throw new FormatException(
                $"Invalid line '{line}' in '{sourceName}' (line {lineNumber}). Expected 'key: value'.");

        var key = parts[0];
        var value = parts[1];
        if (key.Length == 0)
            throw new FormatException(
                $"Invalid line '{line}' in '{sourceName}' (line {lineNumber}). Empty key.");

        if (result.ContainsKey(key))
            logger.Log(LogLevel.Warning, nameof(KeyValueFileParser),
                new LogMessageBuilder()
                    .AddContext("filePath", sourceName)
                    .AddContext("line", lineNumber)
                    .AddContext("key", key)
                    .Build($"Duplicate key '{key}' in '{sourceName}' (line {lineNumber}); later value wins."));

        result[key] = value;
    }
}
