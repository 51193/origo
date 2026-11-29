using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace ApiInventoryTool.Tests;

/// <summary>
///     Verifies the family-level waiver file and its link to the per-line
///     approved breaks.
/// </summary>
public class WaiverRegistryTests
{
    private static readonly string[] _defaultLines = ["M:A.Gone()"];
    private static readonly string[] _duplicateLines = ["M:A.Gone()", "M:A.Gone()"];
    private static readonly string[] _emptyLine = [""];

    [Fact]
    public void Load_EmptyWaiversArray_IsValid()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", """{ "schemaVersion": 1, "waivers": [] }""");

            var result = WaiverRegistry.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
            Assert.Empty(result.Waivers);
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_ValidWaiver_IsReturned()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", ValidWaiverJson("M:A.Gone()"));

            var result = WaiverRegistry.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
            var waiver = Assert.Single(result.Waivers);
            Assert.Equal("grid-utility", waiver.Family);
            Assert.Equal("R-UTIL", waiver.RemovalCondition);
            Assert.Equal("0.1.1", waiver.Release);
            Assert.Equal(["M:A.Gone()"], waiver.ApprovedBreakLines);
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Theory]
    [InlineData("""{ "schemaVersion": 2, "waivers": [] }""", "schemaVersion")]
    [InlineData("""{ "schemaVersion": 1 }""", "missing its 'waivers' array")]
    [InlineData("""{ "schemaVersion": 1, "waivers": [ { "id": "", "family": "f", "removalCondition": "R-UTIL", "owner": "o", "approver": "a", "approvedAt": "2026-11-30", "mergeTip": "abc", "release": "0.1.1", "evidence": "e", "approvedBreakLines": ["M:A.Gone()"], "revisit": "0.2.0" } ] }""", "empty id")]
    [InlineData("""{ "schemaVersion": 1, "waivers": [ { "id": "w1", "family": "f", "removalCondition": "R-UTIL", "owner": "o", "approver": "a", "approvedAt": "2026-11-30", "mergeTip": "abc", "release": "next", "evidence": "e", "approvedBreakLines": ["M:A.Gone()"], "revisit": "0.2.0" } ] }""", "formal x.y.z")]
    [InlineData("""{ "schemaVersion": 1, "waivers": [ { "id": "w1", "family": "f", "removalCondition": "UTIL", "owner": "o", "approver": "a", "approvedAt": "2026-11-30", "mergeTip": "abc", "release": "0.1.1", "evidence": "e", "approvedBreakLines": ["M:A.Gone()"], "revisit": "0.2.0" } ] }""", "R-<CODE>")]
    [InlineData("""{ "schemaVersion": 1, "waivers": [ { "id": "w1", "family": "f", "removalCondition": "R-UTIL", "owner": "o", "approver": "a", "approvedAt": "2026-11-30", "mergeTip": "abc", "release": "0.1.1", "evidence": "e", "approvedBreakLines": [], "revisit": "0.2.0" } ] }""", "at least one approved-break line")]
    public void Load_InvalidWaiver_FailsExplicitly(string json, string expectedError)
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", json);

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors,
                error => error.Contains(expectedError, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_MissingFile_FailsExplicitly()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var result = WaiverRegistry.Load(Path.Combine(directory, "missing.json"));

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("was not found", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_InvalidJson_FailsExplicitly()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", "{ not json");

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("not valid JSON", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_NullDocument_FailsExplicitly()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", "null");

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("contains no document", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_DuplicateId_FailsExplicitly()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var waiver = JsonSerializer.Serialize(new
            {
                id = "w1",
                family = "f",
                removalCondition = "R-UTIL",
                owner = "o",
                approver = "a",
                approvedAt = "2026-11-30",
                mergeTip = "abc",
                release = "0.1.1",
                evidence = "e",
                approvedBreakLines = _defaultLines,
                revisit = "0.2.0",
            });
            var path = WriteFile(directory, "waivers.json",
                $$"""{ "schemaVersion": 1, "waivers": [ {{waiver}}, {{waiver}} ] }""");

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("duplicates waiver id", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Theory]
    [InlineData("id")]
    [InlineData("family")]
    [InlineData("removalCondition")]
    [InlineData("owner")]
    [InlineData("approver")]
    [InlineData("approvedAt")]
    [InlineData("mergeTip")]
    [InlineData("release")]
    [InlineData("evidence")]
    [InlineData("revisit")]
    public void Load_EmptyRequiredField_Fails(string field)
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", WaiverJsonWith(field, string.Empty));

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("empty", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_EmptyAndDuplicateApprovedBreakLines_Fail()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var emptyLine = WriteFile(directory, "empty.json", WaiverJsonWith("approvedBreakLines", _emptyLine));
            var emptyResult = WaiverRegistry.Load(emptyLine);
            Assert.False(emptyResult.Succeeded);
            Assert.Contains(emptyResult.Errors, error => error.Contains("empty approved-break line", StringComparison.Ordinal));

            var duplicateLine = WriteFile(directory, "duplicate.json",
                WaiverJsonWith("approvedBreakLines", _duplicateLines));
            var duplicateResult = WaiverRegistry.Load(duplicateLine);
            Assert.False(duplicateResult.Succeeded);
            Assert.Contains(duplicateResult.Errors,
                error => error.Contains("duplicates approved-break line", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void ValidateLinks_NullMigration_Fails()
    {
        var breaks = new[]
        {
            new ApprovedBreak { Assembly = "A", Api = "M:A.Gone()", Reason = "r" },
        };

        var failures = WaiverRegistry.ValidateLinks(breaks, WaiverRegistry.Empty);

        Assert.Contains(failures, failure => failure.Contains("must have a migration record", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLinks_NoneBreakWithMatchingWaiver_IsValid()
    {
        var breaks = new[] { NoneBreak("A", "M:A.Gone()", "w1") };
        var waivers = new[] { Waiver("w1", "0.1.1", ["M:A.Gone()"]) };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers);

        Assert.Empty(failures);
    }

    [Fact]
    public void ValidateLinks_UnknownWaiver_Fails()
    {
        var breaks = new[] { NoneBreak("A", "M:A.Gone()", "missing") };
        var waivers = new[] { Waiver("w1", "0.1.1", ["M:A.Gone()"]) };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers);

        Assert.Contains(failures, failure => failure.Contains("unknown waiver", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLinks_WaiverLineWithoutBreak_Fails()
    {
        var breaks = Array.Empty<ApprovedBreak>();
        var waivers = new[] { Waiver("w1", "0.1.1", ["M:A.Gone()"]) };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers);

        Assert.Contains(failures, failure => failure.Contains("without a none approved break", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLinks_ReleaseMismatch_Fails()
    {
        var breaks = new[] { NoneBreak("A", "M:A.Gone()", "w1") };
        var waivers = new[] { Waiver("w1", "0.1.2", ["M:A.Gone()"]) };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers);

        Assert.Contains(failures, failure => failure.Contains("does not match migration release", StringComparison.Ordinal));
    }

    private static ApiWaiver Waiver(string id, string release, string[] lines) =>
        new()
        {
            Id = id,
            Family = "grid-utility",
            RemovalCondition = "R-UTIL",
            Owner = "51193",
            Approver = "51193",
            ApprovedAt = "2026-11-30",
            MergeTip = "335c27ab",
            Release = release,
            Evidence = "No sample, tool, or framework consumer.",
            ApprovedBreakLines = [.. lines],
            Revisit = "0.2.0",
        };

    private static ApprovedBreak NoneBreak(string assembly, string api, string waiverId) =>
        new()
        {
            Assembly = assembly,
            Api = api,
            Reason = "No consumer outside the family",
            Migration = new ApprovedBreakMigration
            {
                Kind = ApprovedBreakMigrationKinds.None,
                WaiverId = waiverId,
                Evidence = "No sample, tool, or framework consumer.",
                Release = "0.1.1",
            },
        };

    private static string WaiverJsonWith(string field, object value)
    {
        var waiver = new Dictionary<string, object?>
        {
            ["id"] = "w1",
            ["family"] = "grid-utility",
            ["removalCondition"] = "R-UTIL",
            ["owner"] = "51193",
            ["approver"] = "51193",
            ["approvedAt"] = "2026-11-30",
            ["mergeTip"] = "335c27ab",
            ["release"] = "0.1.1",
            ["evidence"] = "No sample, tool, or framework consumer.",
            ["approvedBreakLines"] = _defaultLines,
            ["revisit"] = "0.2.0",
        };
        waiver[field] = value;
        return JsonSerializer.Serialize(new { schemaVersion = 1, waivers = new[] { waiver } });
    }

    private static string ValidWaiverJson(string line) =>
        $$"""
        {
          "schemaVersion": 1,
          "waivers": [
            {
              "id": "w1",
              "family": "grid-utility",
              "removalCondition": "R-UTIL",
              "owner": "51193",
              "approver": "51193",
              "approvedAt": "2026-11-30",
              "mergeTip": "335c27ab",
              "release": "0.1.1",
              "evidence": "No sample, tool, or framework consumer.",
              "approvedBreakLines": ["{{line}}"],
              "revisit": "0.2.0"
            }
          ]
        }
        """;

    private static string WriteFile(string directory, string name, string content)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }
}
