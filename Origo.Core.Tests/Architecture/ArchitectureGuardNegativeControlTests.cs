using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Negative controls for the private-field naming convention guard.
/// </summary>
public class ArchitectureGuardNegativeControlTests
{
    private sealed class CleanFieldFixture
    {
        private readonly int _value = 1;
        private readonly int _other = 2;

        public int Total => _value + _other;
    }

    private sealed class ViolatingFieldFixture
    {
        private static readonly int staticName = 4;
        private readonly int violatingName = 3;

        public int InstanceValue => violatingName;

        public static int StaticValue => staticName;
    }

    [Fact]
    public void PrivateFieldNamingConvention_ReportsNonConformingPrivateFields()
    {
        Assert.Equal(3, new CleanFieldFixture().Total);
        Assert.Equal(3, new ViolatingFieldFixture().InstanceValue);
        Assert.Equal(4, ViolatingFieldFixture.StaticValue);

        var violations = PrivateFieldNamingConvention.FindViolations(
            [typeof(CleanFieldFixture), typeof(ViolatingFieldFixture)]);

        Assert.Equal(
            [
                $"{typeof(ViolatingFieldFixture).FullName}.staticName",
                $"{typeof(ViolatingFieldFixture).FullName}.violatingName"
            ],
            violations);
    }

    [Fact]
    public void PrivateFieldNamingConvention_CleanFixture_ReportsNoViolations() =>
        Assert.Empty(PrivateFieldNamingConvention.FindViolations([typeof(CleanFieldFixture)]));

    [Fact]
    public void PrivateFieldNamingConvention_AssemblyScan_ReportsFixtureViolations()
    {
        var violations = PrivateFieldNamingConvention.FindViolations(
            typeof(ArchitectureGuardNegativeControlTests).Assembly);

        Assert.Contains($"{typeof(ViolatingFieldFixture).FullName}.staticName", violations);
        Assert.Contains($"{typeof(ViolatingFieldFixture).FullName}.violatingName", violations);
    }
}
