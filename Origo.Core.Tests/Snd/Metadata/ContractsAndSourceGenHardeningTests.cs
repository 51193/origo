using System;
using System.Collections.Generic;
using Origo.Core.Blackboard;
using Origo.Core.DataSource;
using Origo.Core.Snd.Metadata;
using Origo.Core.Utility;
using Xunit;

namespace Origo.Core.Tests;

public sealed class ContractsAndSourceGenHardeningTests
{
    [Fact]
    public void TypedData_FromPolymorphic_ObjectAndNullable_PreservesInlineKindAndEquality()
    {
        var fromObject = TypedData.From<object>(42);
        Assert.True(fromObject.TryGetInt32(out var intVal));
        Assert.Equal(42, intVal);
        Assert.Equal((TypedData)42, fromObject);

        int? nullableInt = 99;
        var fromNullable = TypedData.From(nullableInt);
        Assert.True(fromNullable.TryGetInt32(out var nullableVal));
        Assert.Equal(99, nullableVal);
        Assert.Equal((TypedData)99, fromNullable);
    }

    [Fact]
    public void TypedData_Equals_SignedZeroFloatsAndDoubles_AreEqualWithSameHashCode()
    {
        var posZeroF = (TypedData)0.0f;
        var negZeroF = (TypedData)(-0.0f);
        Assert.True(posZeroF.Equals(negZeroF));
        Assert.Equal(posZeroF.GetHashCode(), negZeroF.GetHashCode());

        var posZeroD = (TypedData)0.0d;
        var negZeroD = (TypedData)(-0.0d);
        Assert.True(posZeroD.Equals(negZeroD));
        Assert.Equal(posZeroD.GetHashCode(), negZeroD.GetHashCode());
    }

    [Fact]
    public void PathUtility_Combine_AllowsNonTraversalDoubleDotsAndTrimsLeadingBackslashes()
    {
        Assert.Equal("saves/save..", PathUtility.Combine("saves", "save.."));
        Assert.Equal("saves/foo../meta.json", PathUtility.Combine("saves", "foo../meta.json"));
        Assert.Equal("user://sub/file.json", PathUtility.Combine("user://", "\\sub/file.json"));
        Assert.Equal("saves/sub", PathUtility.Combine("saves", "\\sub"));

        Assert.Throws<ArgumentException>(() => PathUtility.Combine("saves", ".."));
        Assert.Throws<ArgumentException>(() => PathUtility.Combine("saves", "a/../b"));
        Assert.Throws<ArgumentException>(() => PathUtility.Combine("saves", "a/.."));
    }

    [Fact]
    public void PathUtility_NormalizeDirectoryPath_NormalizesExtraSeparatorsOnDriveRoot()
    {
        Assert.Equal("C:/", PathUtility.NormalizeDirectoryPath("C:///"));
        Assert.Equal(@"C:\", PathUtility.NormalizeDirectoryPath(@"C:\\\"));
    }

    [Fact]
    public void DataSourceConverterRegistry_ReadGenericFallback_ReturnsNullWhenBaseConverterReturnsNull()
    {
        var registry = new DataSourceConverterRegistry();
        registry.Register(new NullReturningBaseConverter());

        var result = registry.Read<DerivedSample>(DataSourceNode.CreateNull());
        Assert.Null(result);
    }

    [Fact]
    public void SndMetaFluentBuilder_AddObserverBinding_InvalidLaterIndex_DoesNotMutateMetadata()
    {
        var builder = new SndMetaFluentBuilder("Observer");
        Assert.Throws<ArgumentException>(() =>
            builder.AddObserverBinding("Target", "valid.observer", "   "));

        var meta = builder.Build();
        Assert.Empty(meta.StrategyMetaData!.ObserverIndices);
    }

    [Fact]
    public void Blackboard_DeserializeAll_RejectsBlankKey()
    {
        var bb = new Origo.Core.Blackboard.Blackboard();
        var data = new Dictionary<string, TypedData>
        {
            ["   "] = (TypedData)1
        };

        Assert.Throws<ArgumentException>(() => bb.DeserializeAll(data));
    }

    private class BaseSample;

    private sealed class DerivedSample : BaseSample;

    private sealed class NullReturningBaseConverter : DataSourceConverter<BaseSample?>
    {
        public override DataSourceNode Write(BaseSample? value) => DataSourceNode.CreateNull();
        public override BaseSample? Read(DataSourceNode node) => null;
    }
}
