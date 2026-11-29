using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ApiInventoryTool;

/// <summary>One exact previous-baseline line covered by a family waiver.</summary>
internal sealed class WaiverLine
{
    /// <summary>Shell assembly simple name the line belongs to.</summary>
    public string Assembly { get; set; } = string.Empty;

    /// <summary>Exact previous-baseline API line.</summary>
    public string Api { get; set; } = string.Empty;
}

/// <summary>
///     One family-level decision to remove a capability without a replacement.
///     The waiver records the owner, approver, date, merge tip, release, the
///     no-consumer evidence, the exact approved-break lines it covers, and the
///     revisit point. The per-line approved breaks reference the waiver by id.
/// </summary>
internal sealed class ApiWaiver
{
    /// <summary>Stable waiver id referenced by <c>migration.waiverId</c>.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Capability family, for example <c>grid-utility</c>.</summary>
    public string Family { get; set; } = string.Empty;

    /// <summary>Removal condition code, for example <c>R-UTIL</c>.</summary>
    public string RemovalCondition { get; set; } = string.Empty;

    /// <summary>Owner who prepared the removal.</summary>
    public string Owner { get; set; } = string.Empty;

    /// <summary>Maintainer who approved the waiver; must be in the allowlist.</summary>
    public string Approver { get; set; } = string.Empty;

    /// <summary>Approval date, <c>YYYY-MM-DD</c>; must not be in the future.</summary>
    public string ApprovedAt { get; set; } = string.Empty;

    /// <summary>
    ///     The approved removal change: its full 40-character commit SHA (recorded
    ///     by a follow-up metadata commit when the change cannot name itself), or
    ///     a tracked pull-request id or URL.
    /// </summary>
    public string MergeTip { get; set; } = string.Empty;

    /// <summary>Formal release (<c>x.y.z</c>) that carries the removal.</summary>
    public string Release { get; set; } = string.Empty;

    /// <summary>No-consumer evidence citing the ledger row and the search/inventory used.</summary>
    public string Evidence { get; set; } = string.Empty;

    /// <summary>Exact previous-baseline lines covered by this waiver.</summary>
    public List<WaiverLine>? ApprovedBreakLines { get; set; }

    /// <summary>Release at which the waiver is revisited; must be after the carrying release.</summary>
    public string Revisit { get; set; } = string.Empty;
}

/// <summary>Serialized waiver document.</summary>
internal sealed class WaiverDocument
{
    /// <summary>Waiver schema version.</summary>
    public int SchemaVersion { get; set; }

    /// <summary>Family-level waivers.</summary>
    public List<ApiWaiver>? Waivers { get; set; }
}

/// <summary>Result of loading and validating the waiver file.</summary>
internal sealed record WaiverLoadResult(IReadOnlyList<ApiWaiver> Waivers, IReadOnlyList<string> Errors)
{
    /// <summary>True when the file parsed and every entry passed validation.</summary>
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
///     Loads the tracked family-level waiver file and validates the links
///     between waivers and the per-line approved breaks.
/// </summary>
internal static class WaiverRegistry
{
    /// <summary>Repository-relative path of the tracked waiver file.</summary>
    public const string DefaultRelativePath = "tools/ApiInventoryTool/shell-api-waivers.json";

    /// <summary>Known removal-condition codes from the classification manual.</summary>
    private static readonly HashSet<string> _removalConditions = new(StringComparer.Ordinal)
    {
        "R-HOST",
        "R-SND",
        "R-DATA",
        "R-SAVE",
        "R-CONSOLE",
        "R-UTIL",
        "R-GODOT-ENTRY",
        "R-GODOT-SHELL",
        "R-GODOT-TOOLING",
        "R-BRIDGE",
    };

    /// <summary>Maintainers allowed to approve a family waiver.</summary>
    private static readonly HashSet<string> _maintainers = new(StringComparer.Ordinal)
    {
        "51193",
    };

    private const int _currentSchemaVersion = 1;

    private static readonly JsonSerializerOptions _options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>An empty registry for a comparison without a waiver file.</summary>
    public static IReadOnlyList<ApiWaiver> Empty => [];

    /// <summary>Loads and validates the waiver file at <paramref name="path" />.</summary>
    public static WaiverLoadResult Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
            return new WaiverLoadResult([], [$"waiver file was not found: '{path}'."]);

        WaiverDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<WaiverDocument>(File.ReadAllText(path), _options);
        }
        catch (JsonException exception)
        {
            return new WaiverLoadResult([], [$"waiver file '{path}' is not valid JSON: {exception.Message}"]);
        }

        if (document is null)
            return new WaiverLoadResult([], [$"waiver file '{path}' contains no document."]);
        if (document.SchemaVersion != _currentSchemaVersion)
            return new WaiverLoadResult(
                [],
                [$"waiver file '{path}' schemaVersion must be {_currentSchemaVersion}."]);
        if (document.Waivers is null)
            return new WaiverLoadResult([], [$"waiver file '{path}' is missing its 'waivers' array."]);

        var errors = new List<string>();
        var waivers = new List<ApiWaiver>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < document.Waivers.Count; index++)
        {
            var waiver = document.Waivers[index];
            var label = $"waiver #{index + 1}";
            if (waiver is null)
            {
                errors.Add($"{label} is null.");
                continue;
            }

            ValidateRequired(waiver, label, errors);
            if (!_removalConditions.Contains(waiver.RemovalCondition))
            {
                errors.Add(
                    $"{label} removal condition '{waiver.RemovalCondition}' is not a known R-* code.");
            }

            if (!_maintainers.Contains(waiver.Approver))
                errors.Add($"{label} approver '{waiver.Approver}' is not in the maintainer allowlist.");
            if (!TryParseDate(waiver.ApprovedAt, out var approvedAt))
                errors.Add($"{label} approvedAt '{waiver.ApprovedAt}' must be a valid YYYY-MM-DD date.");
            else if (approvedAt > DateOnly.FromDateTime(DateTime.Now))
                errors.Add($"{label} approvedAt '{waiver.ApprovedAt}' must not be in the future.");
            if (!ApprovedBreakPatterns.MergeTip().IsMatch(waiver.MergeTip))
                errors.Add(
                    $"{label} mergeTip must be a full 40-character SHA, a #<pr> id, or a tracked PR URL.");
            if (!ApprovedBreakPatterns.Release().IsMatch(waiver.Release))
                errors.Add($"{label} release '{waiver.Release}' must be a formal x.y.z version.");
            if (!ApprovedBreakPatterns.Release().IsMatch(waiver.Revisit))
                errors.Add($"{label} revisit '{waiver.Revisit}' must be a formal x.y.z version.");

            if (!seenIds.Add(waiver.Id))
                errors.Add($"{label} duplicates waiver id '{waiver.Id}'.");
            if (!string.IsNullOrWhiteSpace(waiver.Evidence)
                && (!waiver.Evidence.Contains("ledger", StringComparison.OrdinalIgnoreCase)
                    || !waiver.Evidence.Contains("search", StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add(
                    $"{label} evidence must cite the ledger row and the search/inventory used.");
            }

            ValidateLines(waiver, label, errors);

            if (string.IsNullOrWhiteSpace(waiver.Id) || string.IsNullOrWhiteSpace(waiver.Family))
                continue;

            waivers.Add(waiver);
        }

        return errors.Count == 0
            ? new WaiverLoadResult(waivers, [])
            : new WaiverLoadResult([], errors);
    }

    /// <summary>
    ///     Validates that every <c>none</c> approved break names an existing
    ///     waiver, that the waiver lists the exact assembly+line pair and
    ///     release, that each waiver line has exactly one matching break, and
    ///     that the revisit point is after the current release.
    /// </summary>
    public static IReadOnlyList<string> ValidateLinks(
        IReadOnlyList<ApprovedBreak> breaks,
        IReadOnlyList<ApiWaiver> waivers,
        string currentRelease)
    {
        ArgumentNullException.ThrowIfNull(breaks);
        ArgumentNullException.ThrowIfNull(waivers);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentRelease);

        var failures = new List<string>();
        foreach (var approved in breaks)
        {
            if (approved.Migration is null)
            {
                failures.Add(
                    $"approved break must have a migration record: {approved.Assembly}: {approved.Api}");
            }
        }

        if (!Version.TryParse(currentRelease, out var currentVersion))
        {
            failures.Add($"current release '{currentRelease}' must be a formal x.y.z version.");
            return failures;
        }

        var byId = waivers.ToDictionary(waiver => waiver.Id, StringComparer.Ordinal);
        var waiverByLine = new Dictionary<(string Assembly, string Api), string>();
        foreach (var waiver in waivers)
        {
            if (!Version.TryParse(waiver.Revisit, out var revisitVersion))
                failures.Add($"waiver '{waiver.Id}' revisit '{waiver.Revisit}' must be a formal x.y.z version.");
            else if (revisitVersion <= currentVersion)
                failures.Add(
                    $"waiver '{waiver.Id}' revisit '{waiver.Revisit}' must be after the current release " +
                    $"'{currentRelease}'.");

            foreach (var line in waiver.ApprovedBreakLines ?? [])
            {
                var key = (line.Assembly, line.Api);
                if (waiverByLine.TryGetValue(key, out var otherWaiverId))
                {
                    failures.Add(
                        $"line is covered by multiple waivers ('{otherWaiverId}' and '{waiver.Id}'): " +
                        $"{line.Assembly}: {line.Api}");
                }
                else
                {
                    waiverByLine[key] = waiver.Id;
                }
            }
        }

        var noneBreaks = breaks
            .Where(approved => string.Equals(
                approved.Migration?.Kind,
                ApprovedBreakMigrationKinds.None,
                StringComparison.Ordinal))
            .ToList();
        foreach (var approved in noneBreaks)
        {
            var migration = approved.Migration!;
            if (string.IsNullOrWhiteSpace(migration.WaiverId))
            {
                failures.Add($"none migration must name a waiver id: {approved.Assembly}: {approved.Api}");
                continue;
            }

            if (!byId.TryGetValue(migration.WaiverId, out var waiver))
            {
                failures.Add($"none migration names unknown waiver '{migration.WaiverId}': {approved.Api}");
                continue;
            }

            if (waiver.ApprovedBreakLines is null
                || !waiver.ApprovedBreakLines.Any(line =>
                    string.Equals(line.Assembly, approved.Assembly, StringComparison.Ordinal)
                    && string.Equals(line.Api, approved.Api, StringComparison.Ordinal)))
            {
                failures.Add(
                    $"waiver '{waiver.Id}' does not list approved-break line " +
                    $"{approved.Assembly}: {approved.Api}");
            }

            if (!string.Equals(waiver.Release, migration.Release, StringComparison.Ordinal))
            {
                failures.Add(
                    $"waiver '{waiver.Id}' release '{waiver.Release}' does not match migration release " +
                    $"'{migration.Release}' for: {approved.Api}");
            }
        }

        foreach (var (line, waiverId) in waiverByLine)
        {
            if (!noneBreaks.Any(approved =>
                    string.Equals(approved.Assembly, line.Assembly, StringComparison.Ordinal)
                    && string.Equals(approved.Api, line.Api, StringComparison.Ordinal)))
            {
                failures.Add(
                    $"waiver '{waiverId}' lists a line without a none approved break: " +
                    $"{line.Assembly}: {line.Api}");
            }
        }

        return failures;
    }

    private static void ValidateLines(ApiWaiver waiver, string label, List<string> errors)
    {
        if (waiver.ApprovedBreakLines is null || waiver.ApprovedBreakLines.Count == 0)
        {
            errors.Add($"{label} must list at least one approved-break line.");
            return;
        }

        var seen = new HashSet<(string Assembly, string Api)>();
        foreach (var line in waiver.ApprovedBreakLines)
        {
            if (line is null)
            {
                errors.Add($"{label} has a null approved-break line.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(line.Assembly))
                errors.Add($"{label} has an approved-break line with an empty assembly.");
            if (string.IsNullOrWhiteSpace(line.Api))
                errors.Add($"{label} has an approved-break line with an empty api line.");
            if (string.IsNullOrWhiteSpace(line.Assembly) || string.IsNullOrWhiteSpace(line.Api))
                continue;

            if (!seen.Add((line.Assembly, line.Api)))
                errors.Add($"{label} duplicates approved-break line: {line.Assembly}: {line.Api}");
        }
    }

    private static bool TryParseDate(string value, out DateOnly date) =>
        DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);

    private static void ValidateRequired(ApiWaiver waiver, string label, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(waiver.Id))
            errors.Add($"{label} has an empty id.");
        if (string.IsNullOrWhiteSpace(waiver.Family))
            errors.Add($"{label} has an empty family.");
        if (string.IsNullOrWhiteSpace(waiver.RemovalCondition))
            errors.Add($"{label} has an empty removal condition.");
        if (string.IsNullOrWhiteSpace(waiver.Owner))
            errors.Add($"{label} has an empty owner.");
        if (string.IsNullOrWhiteSpace(waiver.Approver))
            errors.Add($"{label} has an empty approver.");
        if (string.IsNullOrWhiteSpace(waiver.ApprovedAt))
            errors.Add($"{label} has an empty approvedAt.");
        if (string.IsNullOrWhiteSpace(waiver.MergeTip))
            errors.Add($"{label} has an empty mergeTip.");
        if (string.IsNullOrWhiteSpace(waiver.Release))
            errors.Add($"{label} has an empty release.");
        if (string.IsNullOrWhiteSpace(waiver.Evidence))
            errors.Add($"{label} has empty evidence.");
        if (string.IsNullOrWhiteSpace(waiver.Revisit))
            errors.Add($"{label} has an empty revisit point.");
    }
}
