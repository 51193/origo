using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Reflection;
using Origo.Core;
using Origo.Core.Abstractions.Entity;
using Origo.Core.DataSource;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Origo.TestSupport;
using Xunit;

namespace Origo.Core.Tests;

public enum TestItemTier
{
    Common = 0,
    Rare = 1,
    Mythic = 2
}

[SndDataModel("test.weapon_slot")]
public sealed partial record TestWeaponSlotModel(
    string Id,
    int Level,
    bool Evolved,
    TestItemTier Tier,
    float Cooldown,
    string? Enchantment);

[SndDataModel("test.grid_coord")]
public readonly partial record struct TestGridCoordModel(int X, int Y);

[SndDataModel("test.deep_cube")]
public sealed partial record TestDeepCubeModel(
    ImmutableDictionary<string, ImmutableArray<ImmutableArray<int>>> Layers);

[SndDataModel("test.loadout")]
public sealed partial record TestLoadoutModel(
    string Owner,
    Guid RunId,
    DateTime StartedUtc,
    DateTimeOffset LastSaved,
    TimeSpan Elapsed,
    char Rank,
    decimal Balance,
    int? BonusSlot,
    TestGridCoordModel Anchor,
    ImmutableArray<TestWeaponSlotModel> Weapons,
    ImmutableDictionary<string, int> Flags,
    ImmutableArray<ImmutableArray<int>> Matrix)
{
    public int WeaponCount => Weapons.IsDefault ? 0 : Weapons.Length;
}

public sealed class SndDataModelTests
{
    private static readonly DataKey<TestLoadoutModel> _loadoutKey = new("test.loadout");

    private static (TypeStringMapping Mapping, DataSourceConverterRegistry Registry) CreateRegistries()
    {
        var mapping = new TypeStringMapping();
        var registry = new DataSourceConverterRegistry();
        SndDataModelRegistration.RegisterFromAssembly(typeof(TestLoadoutModel).Assembly, mapping, registry);
        return (mapping, registry);
    }

    private static TestLoadoutModel CreateSampleLoadout() => new(
        Owner: "hero",
        RunId: Guid.Parse("12345678-1234-1234-1234-123456789abc"),
        StartedUtc: new DateTime(2026, 6, 15, 12, 30, 45, DateTimeKind.Utc),
        LastSaved: new DateTimeOffset(2026, 6, 15, 20, 30, 45, TimeSpan.FromHours(8)),
        Elapsed: TimeSpan.FromMinutes(12) + TimeSpan.FromMilliseconds(345),
        Rank: 'S',
        Balance: 1234.56m,
        BonusSlot: 3,
        Anchor: new TestGridCoordModel(4, 7),
        Weapons:
        [
            new TestWeaponSlotModel("crossbow", 4, true, TestItemTier.Mythic, 1.25f, "blood"),
            new TestWeaponSlotModel("dagger", 1, false, TestItemTier.Common, 0.5f, null)
        ],
        Flags: ImmutableDictionary<string, int>.Empty
            .Add("zeta", 2)
            .Add("alpha", 1),
        Matrix:
        [
            [1, 2],
            [3, 4]
        ]);

    [Fact]
    public void SndDataModelAttribute_InvalidTypeName_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new SndDataModelAttribute(null!));
        Assert.Throws<ArgumentException>(() => new SndDataModelAttribute(""));
        Assert.Throws<ArgumentException>(() => new SndDataModelAttribute("   "));
    }

    [Fact]
    public void SndDataModelRegistrarAttribute_NullType_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new SndDataModelRegistrarAttribute(null!));
    }

    [Fact]
    public void RegisterFromAssemblies_DeduplicatesAndHandlesAssembliesWithoutModels()
    {
        var mapping = new TypeStringMapping();
        var registry = new DataSourceConverterRegistry();

        var count = SndDataModelRegistration.RegisterFromAssemblies(
            [typeof(TestLoadoutModel).Assembly, typeof(TestLoadoutModel).Assembly, typeof(string).Assembly],
            mapping,
            registry);

        Assert.Equal(1, count);
        Assert.Equal(typeof(TestLoadoutModel), mapping.GetTypeByName("test.loadout"));
        Assert.Equal(typeof(TestWeaponSlotModel), mapping.GetTypeByName("test.weapon_slot"));
        Assert.Equal(typeof(TestGridCoordModel), mapping.GetTypeByName("test.grid_coord"));

        Assert.Throws<ArgumentNullException>(() => SndDataModelRegistration.RegisterFromAssembly(null!, mapping, registry));
        Assert.Throws<ArgumentNullException>(() => SndDataModelRegistration.RegisterFromAssembly(typeof(TestLoadoutModel).Assembly, null!, registry));
        Assert.Throws<ArgumentNullException>(() => SndDataModelRegistration.RegisterFromAssembly(typeof(TestLoadoutModel).Assembly, mapping, null!));
        Assert.Throws<ArgumentNullException>(() => SndDataModelRegistration.RegisterFromAssemblies(null!, mapping, registry));
        Assert.Throws<ArgumentNullException>(() => SndDataModelRegistration.RegisterFromAssemblies([null!], mapping, registry));
    }

    [Fact]
    public void GeneratedConverter_RoundTripsComplexNestedImmutableModel()
    {
        var (_, registry) = CreateRegistries();
        var original = CreateSampleLoadout();

        using var node = registry.Write(original);
        var restored = registry.Read<TestLoadoutModel>(node);

        Assert.Equal(original, restored);
        Assert.Equal(original.GetHashCode(), restored.GetHashCode());
        Assert.Equal(2, restored.WeaponCount);
        Assert.Null(restored.Weapons[1].Enchantment);
    }

    [Fact]
    public void GeneratedConverter_ImmutableDictionarySerialization_IsDeterministicAcrossInsertionOrder()
    {
        var (_, registry) = CreateRegistries();
        var first = CreateSampleLoadout() with
        {
            Flags = ImmutableDictionary<string, int>.Empty.Add("z", 1).Add("a", 2).Add("m", 3)
        };
        var second = CreateSampleLoadout() with
        {
            Flags = ImmutableDictionary<string, int>.Empty.Add("a", 2).Add("m", 3).Add("z", 1)
        };

        using var n1 = registry.Write(first);
        using var n2 = registry.Write(second);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal(["a", "m", "z"], n1["flags"].Keys);
        Assert.Equal(n1.ComputeSha256Hash(), n2.ComputeSha256Hash());
    }

    [Fact]
    public void GeneratedEquality_TreatsDefaultAndEmptyImmutableArrayAsEqual()
    {
        var a = CreateSampleLoadout() with { Weapons = default, Matrix = default };
        var b = CreateSampleLoadout() with
        {
            Weapons = [],
            Matrix = []
        };

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());

        var (_, registry) = CreateRegistries();
        using var node = registry.Write(a);
        var restored = registry.Read<TestLoadoutModel>(node);
        Assert.Equal(b, restored);
    }

    [Fact]
    public void GeneratedConverter_FailFastOnCorruptedOrMissingFields()
    {
        var (_, registry) = CreateRegistries();

        // Non-map root
        using var arrNode = DataSourceNode.CreateArray();
        Assert.Throws<InvalidOperationException>(() => registry.Read<TestGridCoordModel>(arrNode));

        // Missing required property
        using var missingProp = DataSourceNode.CreateObject();
        missingProp.Add("x", DataSourceNode.CreateNumber(1));
        Assert.Throws<InvalidOperationException>(() => registry.Read<TestGridCoordModel>(missingProp));

        // Invalid enum name
        using var badEnum = DataSourceNode.CreateObject();
        badEnum.Add("id", DataSourceNode.CreateString("sword"));
        badEnum.Add("level", DataSourceNode.CreateNumber(1));
        badEnum.Add("evolved", DataSourceNode.CreateBoolean(false));
        badEnum.Add("tier", DataSourceNode.CreateString("UnknownTier"));
        badEnum.Add("cooldown", DataSourceNode.CreateNumber(1.0f));
        badEnum.Add("enchantment", DataSourceNode.CreateNull());
        Assert.Throws<InvalidOperationException>(() => registry.Read<TestWeaponSlotModel>(badEnum));

        // Null in non-nullable string
        using var nullString = DataSourceNode.CreateObject();
        nullString.Add("id", DataSourceNode.CreateNull());
        nullString.Add("level", DataSourceNode.CreateNumber(1));
        nullString.Add("evolved", DataSourceNode.CreateBoolean(false));
        nullString.Add("tier", DataSourceNode.CreateString("Common"));
        nullString.Add("cooldown", DataSourceNode.CreateNumber(1.0f));
        nullString.Add("enchantment", DataSourceNode.CreateNull());
        Assert.Throws<InvalidOperationException>(() => registry.Read<TestWeaponSlotModel>(nullString));

        // Null in non-nullable ImmutableDictionary fails fast on Write
        var brokenLoadout = CreateSampleLoadout() with { Flags = null! };
        Assert.Throws<InvalidOperationException>(() => registry.Write(brokenLoadout));
    }

    [Fact]
    public void DeepThreeLevelNestedCollections_ValueEqualityHashAndRoundTripMatch()
    {
        var (_, registry) = CreateRegistries();
        var a = new TestDeepCubeModel(
            ImmutableDictionary<string, ImmutableArray<ImmutableArray<int>>>.Empty
                .Add("layer1", [[1, 2], [3, 4]]));
        var b = new TestDeepCubeModel(
            ImmutableDictionary<string, ImmutableArray<ImmutableArray<int>>>.Empty
                .Add("layer1", [[1, 2], [3, 4]]));

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());

        using var node = registry.Write(a);
        var restored = registry.Read<TestDeepCubeModel>(node);
        Assert.Equal(a, restored);
        Assert.Equal(a.GetHashCode(), restored.GetHashCode());
    }

    [Fact]
    public void OrigoHost_SystemBlackboardAndEntitySaveLoad_WorkEndToEndWithGeneratedSndDataModel()
    {
        var fs = new MemoryFileSystem();
        var levelJson = """
            [
              {
                "name": "hero",
                "node": { "pairs": {} },
                "strategy": {
                  "lifecycle_indices": [],
                  "active_indices": [],
                  "observer_indices": []
                },
                "data": { "pairs": {} }
              }
            ]
            """;
        var entryJson = """
            {
              "main_menu_level": "level_1",
              "levels": {
                "level_1": { "snd_scene": "levels/level_1.json" }
              }
            }
            """;
        fs.WriteAllText("levels/level_1.json", levelJson, overwrite: true);
        fs.WriteAllText("entry.json", entryJson, overwrite: true);

        var options = new OrigoHostOptions
        {
            Meta = new OrigoMeta("Tests", "1.0.0", "test"),
            FileSystem = fs,
            AutoDiscoverStrategies = false,
            ConfigureStartupRegistry = (mapping, converters) =>
                SndDataModelRegistration.RegisterFromAssembly(typeof(TestLoadoutModel).Assembly, mapping, converters)
        };

        var original = CreateSampleLoadout();
        var updated = original with { Owner = "hero_v2" };

        using (var host = OrigoHost.Create(options))
        {
            host.Context.State.SystemBlackboard.SetValue("last_loadout", original);
            host.Bootstrap();
            host.DriveFrame(0.016);

            var session = host.Runtime.SessionManager.ForegroundSession!;
            var hero = session.FindByName("hero")!;

            var changeCount = 0;
            ((Origo.Core.Snd.Entity.ISndEntityRawSubscription)hero).SubscribeDataRaw(
                _loadoutKey.Name,
                (_, _, _) => changeCount++,
                null);

            hero.SetData(_loadoutKey, original);
            Assert.Equal(1, changeCount);

            // Setting a structurally equal copy with distinct collection instances must NOT fire observers.
            hero.SetData(_loadoutKey, CreateSampleLoadout());
            Assert.Equal(1, changeCount);

            // Setting a modified copy MUST fire observers.
            hero.SetData(_loadoutKey, updated);
            Assert.Equal(2, changeCount);

            // SndMetaData.DeepClone preserves immutable model without corruption.
            var meta = ((Origo.Core.Abstractions.Entity.IEntityLifecycle)hero).BuildMetaData();
            var cloned = meta.DeepClone();
            Assert.Equal(updated, cloned.DataMetaData!.Pairs[_loadoutKey.Name].TryGetDataAs<TestLoadoutModel>());

            host.Context.Persistence.Save.RequestSaveGame("slot_1");
            host.DriveFrame(0.016);
        }

        // Recreate host from scratch: verify system blackboard AND saved slot round-trip cleanly.
        using var reloadedHost = OrigoHost.Create(options);
        Assert.True(reloadedHost.Context.State.SystemBlackboard.TryGet<TestLoadoutModel>("last_loadout", out var bbLoadout));
        Assert.Equal(original, bbLoadout);

        reloadedHost.Bootstrap();
        reloadedHost.DriveFrame(0.016);
        reloadedHost.Context.Persistence.Save.RequestLoadGame("slot_1");
        reloadedHost.DriveFrame(0.016);

        var reloadedHero = reloadedHost.Runtime.SessionManager.ForegroundSession!.FindByName("hero")!;
        Assert.Equal(updated, reloadedHero.GetData(_loadoutKey));
    }
}

internal static class TestTypedDataReadHelper
{
    public static T TryGetDataAs<T>(this TypedData data)
    {
        Assert.True(TypedDataFactory<T>.TryExtract(data, out var value));
        return value;
    }
}
