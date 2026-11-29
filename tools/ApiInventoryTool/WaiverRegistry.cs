using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ApiInventoryTool;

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

    /// <summary>Maintainer who approved the waiver.</summary>
    public string Approver { get; set; } = string.Empty;

    /// <summary>Approval date, <c>YYYY-MM-DD</c>.</summary>
    public string ApprovedAt { get; set; } = string.Empty;

    /// <summary>Merge-tip SHA or tracked pull-request id the approval applies to.</summary>
    public string MergeTip { get; set; } = string.Empty;

    /// <summary>Formal release (<c>x.y.z</c>) that carries the removal.</summary>
    public string Release { get; set; } = string.Empty;

    /// <summary>No-consumer evidence or a reference to the evidence ledger row.</summary>
    public string Evidence { get; set; } = string.Empty;

    /// <summary>Exact previous-baseline lines covered by this waiver.</summary>
    public List<string>? ApprovedBreakLines { get; set; }

    /// <summary>Release or milestone at which the waiver is revisited.</summary>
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
            if (!ApprovedBreakPatterns.Condition().IsMatch(waiver.RemovalCondition))
                errors.Add($"{label} removal condition '{waiver.RemovalCondition}' must match R-<CODE>.");
            if (!ApprovedBreakPatterns.Release().IsMatch(waiver.Release))
                errors.Add($"{label} release '{waiver.Release}' must be a formal x.y.z version.");
            if (!seenIds.Add(waiver.Id))
                errors.Add($"{label} duplicates waiver id '{waiver.Id}'.");

            if (waiver.ApprovedBreakLines is null || waiver.ApprovedBreakLines.Count == 0)
            {
                errors.Add($"{label} must list at least one approved-break line.");
            }
            else
            {
                var seenLines = new HashSet<string>(StringComparer.Ordinal);
                foreach (var line in waiver.ApprovedBreakLines)
                {
                    if (string.IsNullOrWhiteSpace(line))
                        errors.Add($"{label} has an empty approved-break line.");
                    else if (!seenLines.Add(line))
                        errors.Add($"{label} duplicates approved-break line '{line}'.");
                }
            }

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
    ///     waiver, that the waiver lists the exact line and release, and that no
    ///     waiver line is left without a matching approved break.
    /// </summary>
    public static IReadOnlyList<string> ValidateLinks(
        IReadOnlyList<ApprovedBreak> breaks,
        IReadOnlyList<ApiWaiver> waivers)
    {
        ArgumentNullException.ThrowIfNull(breaks);
        ArgumentNullException.ThrowIfNull(waivers);

        var failures = new List<string>();
        var byId = waivers.ToDictionary(waiver => waiver.Id, StringComparer.Ordinal);
        var matchedLines = new HashSet<string>(StringComparer.Ordinal);

        foreach (var approved in breaks)
        {
            var migration = approved.Migration;
            if (migration is null)
            {
                failures.Add($"approved break must have a migration record: {approved.Assembly}: {approved.Api}");
                continue;
            }

            if (!string.Equals(migration.Kind, "none", StringComparison.Ordinal))
                continue;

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

            if (waiver.ApprovedBreakLines is null || !waiver.ApprovedBreakLines.Contains(approved.Api, StringComparer.Ordinal))
                failures.Add($"waiver '{waiver.Id}' does not list approved-break line: {approved.Api}");
            if (!string.Equals(waiver.Release, migration.Release, StringComparison.Ordinal))
                failures.Add(
                    $"waiver '{waiver.Id}' release '{waiver.Release}' does not match migration release " +
                    $"'{migration.Release}' for: {approved.Api}");
            matchedLines.Add(approved.Api);
        }

        foreach (var waiver in waivers)
        {
            foreach (var line in waiver.ApprovedBreakLines ?? [])
            {
                if (!matchedLines.Contains(line))
                    failures.Add($"waiver '{waiver.Id}' lists a line without a none approved break: {line}");
            }
        }

        return failures;
    }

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
