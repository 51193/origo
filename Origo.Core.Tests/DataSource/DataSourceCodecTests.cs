using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Origo.Core.DataSource;
using Origo.Core.DataSource.Codec;
using Origo.Core.DataSource.Converters;
using Origo.Core.Snd.Metadata;
using Origo.Core.StateMachine;
using Xunit;

namespace Origo.Core.Tests;

public class DataSourceCodecTests
{
    // ── 7. JSON codec round-trip ──

    [Fact]
    public void JsonCodec_RoundTrip_ComplexTree()
    {
        var codec = TestFactory.CreateJsonCodec();

        var original = DataSourceNode.CreateObject()
            .Add("name", DataSourceNode.CreateString("test"))
            .Add("count", DataSourceNode.CreateNumber(42))
            .Add("active", DataSourceNode.CreateBoolean(true))
            .Add("nothing", DataSourceNode.CreateNull())
            .Add("tags", DataSourceNode.CreateArray()
                .Add(DataSourceNode.CreateString("a"))
                .Add(DataSourceNode.CreateString("b")))
            .Add("nested", DataSourceNode.CreateObject()
                .Add("inner", DataSourceNode.CreateNumber(3.14)));

        var json = codec.Encode(original);
        var decoded = codec.Decode(json);

        Assert.Equal("test", decoded["name"].AsString());
        Assert.Equal(42, decoded["count"].As<int>());
        Assert.True(decoded["active"].As<bool>());
        Assert.True(decoded["nothing"].IsNull);
        Assert.Equal(2, decoded["tags"].Count);
        Assert.Equal("a", decoded["tags"][0].AsString());
        Assert.Equal("b", decoded["tags"][1].AsString());
        Assert.Equal(3.14, decoded["nested"]["inner"].As<double>(), 0.001);
    }

    [Fact]
    public void JsonCodec_RoundTrip_WellFormedSurrogatePairText()
    {
        var codec = TestFactory.CreateJsonCodec();
        var original = DataSourceNode.CreateObject()
            .Add("emoji", DataSourceNode.CreateString("A\U0001F600B"));

        var json = codec.Encode(original);
        var decoded = codec.Decode(json);

        Assert.Equal("A\U0001F600B", decoded["emoji"].AsString());
        Assert.Equal(original.ComputeSha256Hash(), decoded.ComputeSha256Hash());
    }

    [Fact]
    public void JsonCodec_RoundTrip_TopLevelArray()
    {
        var codec = TestFactory.CreateJsonCodec();

        var original = DataSourceNode.CreateArray()
            .Add(DataSourceNode.CreateNumber(1))
            .Add(DataSourceNode.CreateNumber(2))
            .Add(DataSourceNode.CreateNumber(3));

        var json = codec.Encode(original);
        var decoded = codec.Decode(json);

        Assert.Equal(DataSourceNodeKind.Array, decoded.Kind);
        Assert.Equal(3, decoded.Count);
        Assert.Equal(2, decoded[1].As<int>());
    }

    // ── 8. JSON codec lazy behavior ──

    [Fact]
    public void JsonCodec_Decode_NestedObjectsAreLazy()
    {
        var codec = TestFactory.CreateJsonCodec();
        var json = """{"outer":{"inner":"value"}}""";

        var root = codec.Decode(json);

        // Accessing top-level key should work
        var outer = root["outer"];
        // Inner should be accessible through lazy expansion
        Assert.Equal("value", outer["inner"].AsString());
    }

    [Fact]
    public void JsonCodec_Decode_PrimitivesAreNotLazy()
    {
        var codec = TestFactory.CreateJsonCodec();
        var json = """{"str":"hello","num":42,"bool":true,"nil":null}""";

        var root = codec.Decode(json);

        Assert.Equal(DataSourceNodeKind.Text, root["str"].Kind);
        Assert.Equal(DataSourceNodeKind.Number, root["num"].Kind);
        Assert.Equal(DataSourceNodeKind.Bool, root["bool"].Kind);
        Assert.Equal(DataSourceNodeKind.Null, root["nil"].Kind);
    }

    // ── 9. Map codec round-trip ──

    [Fact]
    public void MapCodec_RoundTrip_FlatObject()
    {
        var codec = TestFactory.CreateMapCodec();

        var original = DataSourceNode.CreateObject()
            .Add("alpha", DataSourceNode.CreateString("one"))
            .Add("beta", DataSourceNode.CreateString("two"));

        var encoded = codec.Encode(original);
        var decoded = codec.Decode(encoded);

        Assert.Equal("one", decoded["alpha"].AsString());
        Assert.Equal("two", decoded["beta"].AsString());
    }

    // ── 10. Map codec parsing edge cases ──

    [Fact]
    public void MapCodec_Decode_IgnoresCommentsAndEmptyLines()
    {
        var codec = TestFactory.CreateMapCodec();
        var text = "# comment\n\nkey: value\n# another comment\nother: data\n";

        var node = codec.Decode(text);

        Assert.Equal(2, node.Keys.Count());
        Assert.Equal("value", node["key"].AsString());
        Assert.Equal("data", node["other"].AsString());
    }

    [Fact]
    public void MapCodec_Decode_HandlesColonsInValues()
    {
        var codec = TestFactory.CreateMapCodec();
        var text = "url: http://example.com:8080/path\n";

        var node = codec.Decode(text);

        Assert.Equal("http://example.com:8080/path", node["url"].AsString());
    }

    [Fact]
    public void MapCodec_Encode_SkipsNullValues()
    {
        var codec = TestFactory.CreateMapCodec();

        var obj = DataSourceNode.CreateObject()
            .Add("keep", DataSourceNode.CreateString("yes"))
            .Add("drop", DataSourceNode.CreateNull());

        var encoded = codec.Encode(obj);

        Assert.Contains("keep: yes", encoded);
        Assert.DoesNotContain("drop", encoded);
    }

    [Fact]
    public void MapCodec_Encode_WritesKeysInOrdinalSortOrder()
    {
        // The manual documents the output order; the encoder sorts keys with
        // StringComparer.Ordinal (not node insertion order), so the reader can
        // rely on a stable byte layout for the same tree.
        var codec = TestFactory.CreateMapCodec();
        var node = DataSourceNode.CreateObject()
            .Add("zeta", DataSourceNode.CreateString("1"))
            .Add("alpha", DataSourceNode.CreateString("2"))
            .Add("Beta", DataSourceNode.CreateString("3"));

        var encoded = codec.Encode(node);

        var keys = encoded
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line[..line.IndexOf(':')])
            .ToArray();
        Assert.Equal(["Beta", "alpha", "zeta"], keys);
    }

    [Fact]
    public void MapCodec_Decode_IsAlwaysStrict_EmptyKeyThrows()
    {
        // Decode has no lenient mode: an empty key cannot round-trip and must
        // fail immediately, matching the codec contract.
        var codec = TestFactory.CreateMapCodec();

        Assert.Throws<FormatException>(() => codec.Decode(": value"));
    }

    [Fact]
    public void JsonCodec_Encode_UnpairedSurrogateText_Throws()
    {
        var codec = TestFactory.CreateJsonCodec();
        var node = DataSourceNode.CreateObject()
            .Add("name", DataSourceNode.CreateString("A\uD800B"));

        var ex = Assert.Throws<InvalidOperationException>(() => codec.Encode(node));
        Assert.Contains("UTF-16", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void JsonCodec_Encode_UnpairedSurrogateKey_Throws()
    {
        var codec = TestFactory.CreateJsonCodec();
        var node = DataSourceNode.CreateObject()
            .Add("key\uDC00", DataSourceNode.CreateString("value"));

        Assert.Throws<InvalidOperationException>(() => codec.Encode(node));
    }

    [Fact]
    public void MapCodec_Encode_UnpairedSurrogateKeyOrValue_Throws()
    {
        var codec = TestFactory.CreateMapCodec();

        Assert.Throws<InvalidOperationException>(() => codec.Encode(
            DataSourceNode.CreateObject().Add("key\uD800", DataSourceNode.CreateString("value"))));
        Assert.Throws<InvalidOperationException>(() => codec.Encode(
            DataSourceNode.CreateObject().Add("key", DataSourceNode.CreateString("a\uDC00"))));
    }

    [Fact]
    public void MapCodec_Encode_LeadingBomKey_Throws()
    {
        var codec = TestFactory.CreateMapCodec();

        using var node = DataSourceNode.CreateObject()
            .Add("\uFEFFname", DataSourceNode.CreateString("value"));
        Assert.Throws<InvalidOperationException>(() => codec.Encode(node));
    }

    [Fact]
    public void RawTextCodec_Encode_UnpairedSurrogate_Throws()
    {
        var codec = new RawStringDataSourceCodec();

        Assert.Throws<InvalidOperationException>(
            () => codec.Encode(DataSourceNode.CreateString("raw\uD800")));
        Assert.Equal("raw text", codec.Encode(DataSourceNode.CreateString("raw text")));
    }

    /// <summary>Verifies that JSON encoding and decoding cover every declared data-source node kind.</summary>
    [Fact]
    public void JsonCodec_Encode_CoversEveryDataSourceNodeKind()
    {
        var codec = TestFactory.CreateJsonCodec();

        var nodes = new (DataSourceNodeKind Kind, DataSourceNode Node)[]
        {
            (DataSourceNodeKind.Map, DataSourceNode.CreateObject().Add("k", DataSourceNode.CreateString("v"))),
            (DataSourceNodeKind.Array, DataSourceNode.CreateArray().Add(DataSourceNode.CreateString("v"))),
            (DataSourceNodeKind.Text, DataSourceNode.CreateString("v")),
            (DataSourceNodeKind.Number, DataSourceNode.CreateNumber("42")),
            (DataSourceNodeKind.Bool, DataSourceNode.CreateBoolean(true)),
            (DataSourceNodeKind.Null, DataSourceNode.CreateNull()),
        };

        // The JSON writer switches on the kind without a fallback arm, so a
        // declared kind that no case handles would emit an incomplete value.
        // Every declared member must appear here; adding one without updating
        // the writer fails this assertion.
        Assert.Equal(Enum.GetValues<DataSourceNodeKind>().Length, nodes.Length);

        foreach (var (kind, node) in nodes)
        {
            Assert.Equal(kind, node.Kind);
            var decoded = codec.Decode(codec.Encode(DataSourceNode.CreateObject().Add("value", node)));
            Assert.Equal(kind, decoded["value"].Kind);
        }
    }
}
