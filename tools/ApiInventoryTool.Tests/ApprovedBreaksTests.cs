using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace ApiInventoryTool.Tests;

/// <summary>
///     Verifies the approved-breaks file: validation and deterministic
///     matching against previous-package failures, including the dormant,
///     obsolete, and wrong-assembly classifications.
/// </summary>
public class ApprovedBreaksTests
{
    [Fact]
    public void Load_EmptyBreaksArray_IsValid()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json", """{ "breaks": [] }""");

            var result = ApprovedBreaksFile.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
            Assert.Empty(result.Breaks);
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_ValidEntry_IsReturned()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json",
                """
                {
                  "breaks": [
                    {
                      "assembly": "Origo.Core.Contracts",
                      "api": "M:Origo.Core.Abstractions.Blackboard.IBlackboard.(bool found, T value) TryGet<T>(string key)",
                      "reason": "Pre-1.0 nullable annotation correction",
                      "migration": {
                        "kind": "replacement",
                        "replacement": "IBlackboard.TryGet<T> returning (bool found, T? value)",
                        "release": "0.2.0"
                      }
                    }
                  ]
                }
                """);

            var result = ApprovedBreaksFile.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
            var entry = Assert.Single(result.Breaks);
            Assert.Equal("Origo.Core.Contracts", entry.Assembly);
            Assert.Contains("TryGet<T>", entry.Api, StringComparison.Ordinal);
            Assert.Equal("Pre-1.0 nullable annotation correction", entry.Reason);
            Assert.Equal("replacement", entry.Migration!.Kind);
            Assert.Equal("IBlackboard.TryGet<T> returning (bool found, T? value)", entry.Migration.Replacement);
            Assert.Equal("0.2.0", entry.Migration.Release);
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_NoneMigration_IsValid()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json",
                """
                {
                  "breaks": [
                    {
                      "assembly": "Origo.Core",
                      "api": "T:Origo.Core.Grid.Astar",
                      "reason": "No consumer outside the family",
                      "migration": {
                        "kind": "none",
                        "waiverId": "test-waiver",
                        "evidence": "No sample, tool, or framework consumer; tests and docs are removed in the same change.",
                        "release": "0.2.0"
                      }
                    }
                  ]
                }
                """);

            var result = ApprovedBreaksFile.Load(path);

            Assert.True(result.Succeeded, string.Join('\n', result.Errors));
            var entry = Assert.Single(result.Breaks);
            Assert.Equal("none", entry.Migration!.Kind);
            Assert.Equal("test-waiver", entry.Migration.WaiverId);
            Assert.Equal("0.2.0", entry.Migration.Release);
            Assert.Null(entry.Migration.Replacement);
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Theory]
    [InlineData("""{ "breaks": [ { "assembly": "", "api": "M:A.B()", "reason": "r", "migration": { "kind": "replacement", "replacement": "R", "release": "0.1.1" } } ] }""", "empty assembly")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "", "reason": "r", "migration": { "kind": "replacement", "replacement": "R", "release": "0.1.1" } } ] }""", "empty api line")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "", "migration": { "kind": "replacement", "replacement": "R", "release": "0.1.1" } } ] }""", "non-empty reason")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "migration": { "kind": "replacement", "replacement": "R", "release": "0.1.1" } } ] }""", "non-empty reason")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r" } ] }""", "migration object")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r", "migration": { "kind": "other", "release": "0.1.1" } } ] }""", "kind")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r", "migration": { "kind": "replacement", "release": "0.1.1" } } ] }""", "name the replacement")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r", "migration": { "kind": "none", "release": "0.1.1" } } ] }""", "family waiver id")]
    [InlineData("""{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r", "migration": { "kind": "replacement", "replacement": "R" } } ] }""", "release")]
    public void Load_InvalidEntry_FailsExplicitly(string json, string expectedError)
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json", json);

            var result = ApprovedBreaksFile.Load(path);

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
    public void Load_DuplicateEntry_FailsExplicitly()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json",
                """
                {
                  "breaks": [
                    { "assembly": "A", "api": "M:A.B()", "reason": "first", "migration": { "kind": "none", "evidence": "e", "release": "0.1.1" } },
                    { "assembly": "A", "api": "M:A.B()", "reason": "second", "migration": { "kind": "none", "evidence": "e", "release": "0.1.1" } }
                  ]
                }
                """);

            var result = ApprovedBreaksFile.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("duplicates", StringComparison.Ordinal));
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
            var path = WriteFile(directory, "approved.json", "{ not json");

            var result = ApprovedBreaksFile.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("not valid JSON", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "breaks": null }""")]
    public void Load_MissingBreaksArray_FailsExplicitly(string json)
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json", json);

            var result = ApprovedBreaksFile.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors,
                error => error.Contains("missing its 'breaks' array", StringComparison.Ordinal));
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
            var result = ApprovedBreaksFile.Load(Path.Combine(directory, "missing.json"));

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("was not found", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Apply_FiltersMatchingRemovalAndKeepsUnapprovedFailures()
    {
        var comparison = CreateComparison(
            [("A", "M:A.Removed()"), ("A", "M:A.Changed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()", "approved before 0.1.0"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.AppliedCount);
        var failure = Assert.Single(result.Failures);
        Assert.Contains("M:A.Changed()", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_AllFailuresApproved_Succeeds()
    {
        var comparison = CreateComparison(
            [("A", "M:A.Removed()"), ("B", "M:B.Changed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()", "approved"),
            Replacement("B", "M:B.Changed()", "approved"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.True(result.Succeeded, string.Join('\n', result.Failures));
        Assert.Equal(2, result.AppliedCount);
        Assert.Empty(result.ObsoleteApprovals);
    }

    [Fact]
    public void Apply_DormantApprovedBreak_FailsDeterministically()
    {
        // The previous baseline still contains the line and the current surface
        // still contains it too, so the approval approves nothing.
        var comparison = CreateComparison([], ("A", "M:A.Kept()"));
        var approved = new[]
        {
            Replacement("A", "M:A.Kept()", "approved"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Equal(0, result.AppliedCount);
        var failure = Assert.Single(result.Failures);
        Assert.Contains("dormant", failure, StringComparison.Ordinal);
        Assert.Contains("M:A.Kept()", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_ObsoleteApprovedBreak_IsIgnoredAndReported()
    {
        // The line vanished from the previous baseline (a newer release absorbed
        // the change), so the approval is obsolete and must not fail the gate.
        var comparison = CreateComparison([], ("A", "M:A.Kept()"));
        var approved = new[]
        {
            Replacement("A", "M:A.Gone()", "approved"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.True(result.Succeeded, string.Join('\n', result.Failures));
        Assert.Equal(0, result.AppliedCount);
        var obsolete = Assert.Single(result.ObsoleteApprovals);
        Assert.Equal("A", obsolete.Assembly);
        Assert.Equal("M:A.Gone()", obsolete.Api);
    }

    [Fact]
    public void Apply_WrongAssemblyApprovedBreak_Fails()
    {
        var comparison = CreateComparison([], ("A", "M:A.Kept()"));
        var approved = new[]
        {
            Replacement("B", "M:A.Kept()", "approved"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        var failure = Assert.Single(result.Failures);
        Assert.Contains("names assembly 'B'", failure, StringComparison.Ordinal);
        Assert.Contains("belongs to 'A'", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_OneApprovalMatchesOnlyOneFailure()
    {
        var comparison = new PreviousPackageComparison(
            [],
            [new ApiRemoval("A", "M:A.Removed()"), new ApiRemoval("A", "M:A.Removed()")],
            new Dictionary<string, IReadOnlyCollection<string>>
            {
                ["A"] = ["M:A.Removed()"],
            });
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()", "approved"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.AppliedCount);
        Assert.Single(result.Failures);
    }

    [Fact]
    public void Apply_MatchesFailureReportedThroughSchemaProjection()
    {
        // A version-1 previous baseline is compared through the schema-1
        // projection; the approved entry must still match the old line the
        // reviewer sees in the previous release baseline.
        var previous = new InventoryDocument
        {
            SchemaVersion = 1,
            Assemblies =
            [
                new AssemblyInventory { Name = "A", Api = ["M:A.Removed()"] },
            ],
        };
        var current = new InventoryDocument
        {
            SchemaVersion = 2,
            Assemblies = [new AssemblyInventory { Name = "A", Api = [] }],
        };
        var comparison = InventoryComparer.ComparePreviousDetailed(previous, current);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()", "approved"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.True(result.Succeeded, string.Join('\n', result.Failures));
        Assert.Equal(1, result.AppliedCount);
    }

    [Fact]
    public void Apply_MissingAssemblyFailure_CannotBeApproved()
    {
        var comparison = new PreviousPackageComparison(
            ["Origo.Core.Contracts"],
            [],
            new Dictionary<string, IReadOnlyCollection<string>>
            {
                ["Origo.Core.Contracts"] = ["T:public Interface X"],
            });
        var approved = new[]
        {
            Replacement("Origo.Core.Contracts", "T:public Interface X", "approved"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("assembly missing", StringComparison.Ordinal));
        Assert.Contains(result.Failures,
            failure => failure.Contains("dormant", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_NoneMigrationWithWaiver_Counts()
    {
        var comparison = CreateComparison([("A", "M:A.Gone()")]);
        var approved = new[]
        {
            NoneBreak("A", "M:A.Gone()", "w1"),
        };
        var waivers = new[] { Waiver("w1", ["M:A.Gone()"]) };

        var result = ApprovedBreakFilter.Apply(comparison, approved, waivers, "0.1.1");

        Assert.True(result.Succeeded, string.Join('\n', result.Failures));
        Assert.Equal(1, result.AppliedCount);
        Assert.Equal(1, result.NoReplacementWaiverCount);
    }

    [Fact]
    public void Apply_NoneMigrationWithoutWaiver_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Gone()")]);
        var approved = new[]
        {
            NoneBreak("A", "M:A.Gone()", "missing"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures, failure => failure.Contains("unknown waiver", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_ReleaseMismatch_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Removed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.2");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("does not match the current source release", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_ReplacementWithWaiverId_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Removed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()"),
        };
        approved[0].Migration!.WaiverId = "w1";

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("must not name a waiver id", StringComparison.Ordinal));
    }

    [Fact]
    public void Load_MigrationWithoutKind_Fails()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json",
                """{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r", "migration": { "release": "0.1.1" } } ] }""");

            var result = ApprovedBreaksFile.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("must have a kind", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_ReplacementWithoutReplacement_Fails()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json",
                """{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r", "migration": { "kind": "replacement", "release": "0.1.1" } } ] }""");

            var result = ApprovedBreaksFile.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("name the replacement", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_NoneWithReplacement_Fails()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var path = WriteFile(directory, "approved.json",
                """{ "breaks": [ { "assembly": "A", "api": "M:A.B()", "reason": "r", "migration": { "kind": "none", "waiverId": "w1", "replacement": "R", "release": "0.1.1" } } ] }""");

            var result = ApprovedBreaksFile.Load(path);

            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Contains("must not name a replacement", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Load_NullDocumentAndNullEntry_Fail()
    {
        var directory = TestAssemblyEmitter.CreateDirectory();
        try
        {
            var nullDocument = ApprovedBreaksFile.Load(WriteFile(directory, "null.json", "null"));
            Assert.False(nullDocument.Succeeded);
            Assert.Contains(nullDocument.Errors, error => error.Contains("contains no document", StringComparison.Ordinal));

            var nullEntry = ApprovedBreaksFile.Load(WriteFile(directory, "null-entry.json", """{ "breaks": [null] }"""));
            Assert.False(nullEntry.Succeeded);
            Assert.Contains(nullEntry.Errors, error => error.Contains("is null", StringComparison.Ordinal));
        }
        finally
        {
            TestAssemblyEmitter.TryDelete(directory);
        }
    }

    [Fact]
    public void Apply_ReplacementWithoutReplacement_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Removed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()"),
        };
        approved[0].Migration!.Replacement = null;

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("name the replacement", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_MissingMigration_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Removed()")]);
        var approved = new[]
        {
            new ApprovedBreak { Assembly = "A", Api = "M:A.Removed()", Reason = "r" },
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("must have a migration record", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_UnknownMigrationKind_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Removed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()"),
        };
        approved[0].Migration!.Kind = "other";

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("must be 'replacement' or 'none'", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_InvalidReleaseFormat_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Removed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()"),
        };
        approved[0].Migration!.Release = "next";

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("formal x.y.z version", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_InvalidCurrentRelease_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Removed()")]);
        var approved = new[]
        {
            Replacement("A", "M:A.Removed()"),
        };

        var result = ApprovedBreakFilter.Apply(comparison, approved, WaiverRegistry.Empty, "next");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("current release 'next'", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_NoneMigrationWithReplacement_Fails()
    {
        var comparison = CreateComparison([("A", "M:A.Gone()")]);
        var approved = new[]
        {
            NoneBreak("A", "M:A.Gone()", "w1"),
        };
        approved[0].Migration!.Replacement = "replacement API";

        var result = ApprovedBreakFilter.Apply(
            comparison,
            approved,
            [Waiver("w1", ["M:A.Gone()"])],
            "0.1.1");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures,
            failure => failure.Contains("must not name a replacement", StringComparison.Ordinal));
    }

    [Fact]
    public void TrackedApprovedBreaksFile_IsValid()
    {
        var path = Path.Combine(FindRepoRoot(), ApprovedBreaksFile.DefaultRelativePath);
        Assert.True(File.Exists(path), $"Approved-breaks file not found: {path}");

        var result = ApprovedBreaksFile.Load(path);

        Assert.True(result.Succeeded, string.Join('\n', result.Errors));
        Assert.All(result.Breaks, entry => Assert.NotNull(entry.Migration));
        foreach (var entry in result.Breaks)
        {
            if (entry.Migration!.Kind == ApprovedBreakMigrationKinds.Replacement)
            {
                Assert.Equal(CurrentSourceRelease(), entry.Migration.Release);
            }
            else
            {
                Assert.Equal(ApprovedBreakMigrationKinds.None, entry.Migration.Kind);
                Assert.False(string.IsNullOrWhiteSpace(entry.Migration.WaiverId));
            }
        }

        var waiverPath = Path.Combine(FindRepoRoot(), WaiverRegistry.DefaultRelativePath);
        Assert.True(File.Exists(waiverPath), $"Waiver file not found: {waiverPath}");
        var waivers = WaiverRegistry.Load(waiverPath);
        Assert.True(waivers.Succeeded, string.Join('\n', waivers.Errors));
        Assert.Empty(WaiverRegistry.ValidateLinks(result.Breaks, waivers.Waivers, CurrentSourceRelease()));
    }

    /// <summary>
    ///     Builds a comparison whose reported failures are
    ///     <paramref name="removals" /> and whose projected previous-baseline
    ///     lines are <paramref name="previousLines" /> (defaulting to the
    ///     removals).
    /// </summary>
    private static ApprovedBreak Replacement(string assembly, string api, string reason = "approved") =>
        new()
        {
            Assembly = assembly,
            Api = api,
            Reason = reason,
            Migration = new ApprovedBreakMigration
            {
                Kind = ApprovedBreakMigrationKinds.Replacement,
                Replacement = "replacement API",
                Release = "0.1.1",
            },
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

    private static ApiWaiver Waiver(string id, string[] lines) =>
        new()
        {
            Id = id,
            Family = "grid-utility",
            RemovalCondition = "R-UTIL",
            Owner = "51193",
            Approver = "51193",
            ApprovedAt = "2026-01-01",
            MergeTip = "335c27ab00000000000000000000000000000000",
            Release = "0.1.1",
            Evidence = "No consumer; ledger row grid-utility; search: grep -rn Origo.Core.Grid.",
            ApprovedBreakLines = [.. lines.Select(line => new WaiverLine { Assembly = "A", Api = line })],
            Revisit = "0.2.0",
        };

    private static PreviousPackageComparison CreateComparison(
        (string Assembly, string Api)[] removals,
        params (string Assembly, string Api)[] previousLines)
    {
        var previous = previousLines.Length == 0 ? removals : previousLines;
        var byAssembly = previous
            .GroupBy(line => line.Assembly, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyCollection<string>)[.. group.Select(line => line.Api)],
                StringComparer.Ordinal);
        return new PreviousPackageComparison(
            [],
            [.. removals.Select(removal => new ApiRemoval(removal.Assembly, removal.Api))],
            byAssembly);
    }

    private static string WriteFile(string directory, string name, string content)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static string CurrentSourceRelease()
    {
        var propsPath = Path.Combine(FindRepoRoot(), "Directory.Build.props");
        var text = File.ReadAllText(propsPath);
        const string open = "<Version>";
        const string close = "</Version>";
        var start = text.IndexOf(open, StringComparison.Ordinal);
        if (start < 0)
            throw new InvalidOperationException($"Directory.Build.props has no <Version>: {propsPath}");
        var end = text.IndexOf(close, start, StringComparison.Ordinal);
        if (end < 0)
            throw new InvalidOperationException($"Directory.Build.props has no </Version>: {propsPath}");
        return text[(start + open.Length)..end].Split('-')[0];
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Origo.sln")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the repository root from the test output directory.");
    }
}
