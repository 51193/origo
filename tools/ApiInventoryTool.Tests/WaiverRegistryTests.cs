using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace ApiInventoryTool.Tests;

/// <summary>
///     Verifies the family-level waiver file, its approval fields, and its
///     one-to-one link to the per-line approved breaks.
/// </summary>
public class WaiverRegistryTests
{
    private const string _fullSha = "335c27ab00000000000000000000000000000000";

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
            var path = WriteFile(directory, "waivers.json", WaiverJson());

            var result = WaiverRegistry.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
            var waiver = Assert.Single(result.Waivers);
            Assert.Equal("grid-utility", waiver.Family);
            Assert.Equal("R-UTIL", waiver.RemovalCondition);
            Assert.Equal("51193", waiver.Owner);
            Assert.Equal("51193", waiver.Approver);
            Assert.Equal("2026-01-01", waiver.ApprovedAt);
            Assert.Equal(_fullSha, waiver.MergeTip);
            Assert.Equal("0.1.1", waiver.Release);
            Assert.Equal("0.2.0", waiver.Revisit);
            var line = Assert.Single(waiver.ApprovedBreakLines!);
            Assert.Equal("A", line.Assembly);
            Assert.Equal("M:A.Gone()", line.Api);
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_GodotRemovalCondition_IsValid()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", WaiverJsonWith("removalCondition", "R-GODOT-ENTRY"));

            var result = WaiverRegistry.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Theory]
    [InlineData("removalCondition", "R-FOO")]
    [InlineData("approver", "99999")]
    [InlineData("approvedAt", "2026-13-40")]
    [InlineData("approvedAt", "2999-01-01")]
    [InlineData("mergeTip", "335c27ab")]
    [InlineData("release", "next")]
    [InlineData("revisit", "next")]
    [InlineData("id", "")]
    [InlineData("family", "")]
    [InlineData("owner", "")]
    [InlineData("approver", "")]
    [InlineData("approvedAt", "")]
    [InlineData("mergeTip", "")]
    [InlineData("removalCondition", "")]
    [InlineData("evidence", "")]
    [InlineData("release", "")]
    [InlineData("revisit", "")]
    public void Load_InvalidWaiver_FailsExplicitly(string field, string value)
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", WaiverJsonWith(field, value));

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.NotEmpty(result.Errors);
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_MissingWaiversArray_Fails()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", """{ "schemaVersion": 1 }""");

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("missing its 'waivers' array", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_NullWaiverEntry_Fails()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", """{ "schemaVersion": 1, "waivers": [null] }""");

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("is null", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_NullAndEmptyAssemblyLines_Fail()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var nullLine = WriteFile(directory, "null-line.json",
                WaiverJsonWith("approvedBreakLines", new object?[] { null }));
            var nullResult = WaiverRegistry.Load(nullLine);
            Assert.False(nullResult.Succeeded);
            Assert.Contains(nullResult.Errors, error => error.Contains("null approved-break line", StringComparison.Ordinal));

            var emptyAssembly = WriteFile(directory, "empty-assembly.json",
                WaiverJsonWith("approvedBreakLines", new object[] { new { assembly = "", api = "M:A.Gone()" } }));
            var emptyResult = WaiverRegistry.Load(emptyAssembly);
            Assert.False(emptyResult.Succeeded);
            Assert.Contains(emptyResult.Errors, error => error.Contains("empty assembly", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void ValidateLinks_InvalidRevisitAndMissingWaiverId_Fail()
    {
        var invalidRevisit = WaiverRegistry.ValidateLinks(
            [NoneBreak("A", "M:A.Gone()", "w1")],
            [Waiver("w1", ["M:A.Gone()"], revisit: "next")],
            "0.1.1");
        Assert.Contains(invalidRevisit, failure => failure.Contains("formal x.y.z version", StringComparison.Ordinal));

        var missingWaiverId = NoneBreak("A", "M:A.Gone()", "w1");
        missingWaiverId.Migration!.WaiverId = null;
        var missing = WaiverRegistry.ValidateLinks(
            [missingWaiverId],
            [Waiver("w1", ["M:A.Gone()"])],
            "0.1.1");
        Assert.Contains(missing, failure => failure.Contains("must name a waiver id", StringComparison.Ordinal));
    }

    [Fact]
    public void Load_CurrentLocalDate_IsAllowed()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var path = WriteFile(directory, "waivers.json", WaiverJsonWith("approvedAt", today));

            var result = WaiverRegistry.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_EvidenceWithoutCitation_Fails()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", WaiverJsonWith("evidence", "No consumer."));

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("ledger", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_WrongSchemaVersion_Fails()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "waivers.json", """{ "schemaVersion": 2, "waivers": [] }""");

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("schemaVersion", StringComparison.Ordinal));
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
            var emptyLine = WriteFile(directory, "empty.json",
                WaiverJsonWith("approvedBreakLines", Array.Empty<object>()));
            var emptyResult = WaiverRegistry.Load(emptyLine);
            Assert.False(emptyResult.Succeeded);
            Assert.Contains(emptyResult.Errors, error => error.Contains("at least one", StringComparison.Ordinal));

            var missingApi = WriteFile(directory, "missing-api.json",
                WaiverJsonWith("approvedBreakLines", new object[] { new { assembly = "A", api = "" } }));
            var missingApiResult = WaiverRegistry.Load(missingApi);
            Assert.False(missingApiResult.Succeeded);
            Assert.Contains(missingApiResult.Errors,
                error => error.Contains("empty api line", StringComparison.Ordinal));

            var duplicateLine = WriteFile(directory, "duplicate.json",
                WaiverJsonWith("approvedBreakLines", new object[]
                {
                    new { assembly = "A", api = "M:A.Gone()" },
                    new { assembly = "A", api = "M:A.Gone()" },
                }));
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
    public void Load_DuplicateId_FailsExplicitly()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var waiver = WaiverJson();
            var document = JsonDocument.Parse(waiver);
            var single = document.RootElement.GetProperty("waivers")[0].GetRawText();
            var path = WriteFile(directory, "waivers.json",
                $$"""{ "schemaVersion": 1, "waivers": [ {{single}}, {{single}} ] }""");

            var result = WaiverRegistry.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("duplicates waiver id", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_MissingFile_InvalidJson_AndNullDocument_Fail()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var missing = WaiverRegistry.Load(Path.Combine(directory, "missing.json"));
            Assert.Contains(missing.Errors, error => error.Contains("was not found", StringComparison.Ordinal));

            var invalidJson = WaiverRegistry.Load(WriteFile(directory, "invalid.json", "{ not json"));
            Assert.Contains(invalidJson.Errors, error => error.Contains("not valid JSON", StringComparison.Ordinal));

            var nullDocument = WaiverRegistry.Load(WriteFile(directory, "null.json", "null"));
            Assert.Contains(nullDocument.Errors, error => error.Contains("contains no document", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void ValidateLinks_NoneBreakWithMatchingWaiver_IsValid()
    {
        var breaks = new[] { NoneBreak("A", "M:A.Gone()", "w1") };
        var waivers = new[] { Waiver("w1", ["M:A.Gone()"]) };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers, "0.1.1");

        Assert.Empty(failures);
    }

    [Fact]
    public void ValidateLinks_AssemblyMismatch_Fails()
    {
        var breaks = new[] { NoneBreak("B", "M:A.Gone()", "w1") };
        var waivers = new[] { Waiver("w1", ["M:A.Gone()"]) };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers, "0.1.1");

        Assert.Contains(failures, failure => failure.Contains("does not list approved-break line", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLinks_DuplicateLineAcrossWaivers_Fails()
    {
        var breaks = new[] { NoneBreak("A", "M:A.Gone()", "w1") };
        var waivers = new[]
        {
            Waiver("w1", ["M:A.Gone()"]),
            Waiver("w2", ["M:A.Gone()"]),
        };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers, "0.1.1");

        Assert.Contains(failures, failure => failure.Contains("multiple waivers", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLinks_RevisitNotAfterCurrentRelease_Fails()
    {
        var breaks = new[] { NoneBreak("A", "M:A.Gone()", "w1") };
        var waivers = new[] { Waiver("w1", ["M:A.Gone()"], revisit: "0.1.1") };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers, "0.1.1");

        Assert.Contains(failures, failure => failure.Contains("must be after the current release", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLinks_UnknownWaiver_MissingLine_AndNullMigration_Fail()
    {
        var unknown = WaiverRegistry.ValidateLinks(
            [NoneBreak("A", "M:A.Gone()", "missing")],
            [Waiver("w1", ["M:A.Gone()"])],
            "0.1.1");
        Assert.Contains(unknown, failure => failure.Contains("unknown waiver", StringComparison.Ordinal));

        var dangling = WaiverRegistry.ValidateLinks([], [Waiver("w1", ["M:A.Gone()"])], "0.1.1");
        Assert.Contains(dangling, failure => failure.Contains("without a none approved break", StringComparison.Ordinal));

        var nullMigration = WaiverRegistry.ValidateLinks(
            [new ApprovedBreak { Assembly = "A", Api = "M:A.Gone()", Reason = "r" }],
            [],
            "0.1.1");
        Assert.Contains(nullMigration, failure => failure.Contains("must have a migration record", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLinks_ReleaseMismatch_Fails()
    {
        var breaks = new[] { NoneBreak("A", "M:A.Gone()", "w1") };
        var waivers = new[] { Waiver("w1", ["M:A.Gone()"], release: "0.1.2") };

        var failures = WaiverRegistry.ValidateLinks(breaks, waivers, "0.1.2");

        Assert.Contains(failures, failure => failure.Contains("does not match migration release", StringComparison.Ordinal));
    }

    private static ApiWaiver Waiver(
        string id,
        string[] lines,
        string release = "0.1.1",
        string revisit = "0.2.0",
        string assembly = "A") =>
        new()
        {
            Id = id,
            Family = "grid-utility",
            RemovalCondition = "R-UTIL",
            Owner = "51193",
            Approver = "51193",
            ApprovedAt = "2026-01-01",
            MergeTip = _fullSha,
            Release = release,
            Evidence = "No consumer; ledger row grid-utility; search: grep -rn Origo.Core.Grid.",
            ApprovedBreakLines = [.. lines.Select(line => new WaiverLine { Assembly = assembly, Api = line })],
            Revisit = revisit,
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
                Release = "0.1.1",
            },
        };

    private static string WaiverJson() =>
        """
        {
          "schemaVersion": 1,
          "waivers": [
            {
              "id": "w1",
              "family": "grid-utility",
              "removalCondition": "R-UTIL",
              "owner": "51193",
              "approver": "51193",
              "approvedAt": "2026-01-01",
              "mergeTip": "335c27ab00000000000000000000000000000000",
              "release": "0.1.1",
              "evidence": "No consumer; ledger row grid-utility; search: grep -rn Origo.Core.Grid.",
              "approvedBreakLines": [
                { "assembly": "A", "api": "M:A.Gone()" }
              ],
              "revisit": "0.2.0"
            }
          ]
        }
        """;

    private static string WaiverJsonWith(string field, object? value)
    {
        var waiver = new Dictionary<string, object?>
        {
            ["id"] = "w1",
            ["family"] = "grid-utility",
            ["removalCondition"] = "R-UTIL",
            ["owner"] = "51193",
            ["approver"] = "51193",
            ["approvedAt"] = "2026-01-01",
            ["mergeTip"] = _fullSha,
            ["release"] = "0.1.1",
            ["evidence"] = "No consumer; ledger row grid-utility; search: grep -rn Origo.Core.Grid.",
            ["approvedBreakLines"] = new object[] { new { assembly = "A", api = "M:A.Gone()" } },
            ["revisit"] = "0.2.0",
        };
        waiver[field] = value;
        var document = new { schemaVersion = 1, waivers = new[] { waiver } };
        return JsonSerializer.Serialize(document);
    }

    private static string WriteFile(string directory, string name, string content)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }
}
