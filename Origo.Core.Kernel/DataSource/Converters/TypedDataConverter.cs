using System;
using Origo.Core.Serialization;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.DataSource.Converters;

/// <summary>
///     Converter between TypedData and DataSourceNode.
///     JSON format: { "type": "Int32", "data": 42 }
/// </summary>
internal sealed class TypedDataConverter : DataSourceConverter<TypedData>
{
    private readonly DataSourceConverterRegistry _registry;
    private readonly TypeStringMapping _typeMapping;

    public TypedDataConverter(TypeStringMapping typeMapping, DataSourceConverterRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(typeMapping);
        ArgumentNullException.ThrowIfNull(registry);
        _typeMapping = typeMapping;
        _registry = registry;
    }

    public override TypedData Read(DataSourceNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != DataSourceNodeKind.Map)
            throw new InvalidOperationException(
                $"TypedData node must be a JSON object ({{ \"type\": ..., \"data\": ... }}), but found {node.Kind}.");

        if (!node.TryGetValue("type", out var typeNode) || typeNode is null || typeNode.IsNull)
            throw new InvalidOperationException(
                "TypedData node is missing the required 'type' property.");

        var typeName = typeNode.AsString();
        var type = _typeMapping.GetTypeByName(typeName);

        if (!node.TryGetValue("data", out var dataNode) || dataNode is null)
            throw new InvalidOperationException(
                $"TypedData node for type '{typeName}' is missing the required 'data' property.");

        if (dataNode.IsNull)
            return CreateNullData(typeName, type);

        var data = _registry.Read(type, dataNode);
        if (data is null)
            return CreateNullData(typeName, type);

        var kind = TypedDataTypeMap.GetKindForType(type);
        if (kind == 0)
            return new TypedData(TypedData.UnregisteredKind, 0, data);

        var (inlineBits, refValue) = TypedDataObjectConverter.FromObject(kind, data);
        return new TypedData(kind, inlineBits, refValue);
    }

    /// <summary>
    ///     Builds the null-data TypedData for a registered reference type.
    ///     Value types and unregistered reference types are rejected as
    ///     corrupted data (fail-fast), because value types cannot represent
    ///     null and unregistered null references lose CLR type identity.
    /// </summary>
    private static TypedData CreateNullData(string typeName, Type type)
    {
        if (type.IsValueType)
            throw new InvalidOperationException(
                $"Cannot deserialize a null 'data' value for value type '{typeName}': " +
                "value types cannot represent null in TypedData storage. " +
                "The save data is corrupted or was written by an incompatible version.");
        var nullKind = TypedDataTypeMap.GetKindForType(type);
        if (nullKind == 0)
            throw new InvalidOperationException(
                $"Cannot deserialize a null 'data' value for unregistered reference type '{typeName}': " +
                "TypedData cannot retain CLR type identity for an unregistered null reference.");
        return new TypedData(nullKind, 0, null);
    }

    public override DataSourceNode Write(TypedData value)
    {
        var typeName = _typeMapping.GetNameByType(value.DataType);

        var node = DataSourceNode.CreateObject();
        node.Add("type", DataSourceNode.CreateString(typeName));
        node.Add("data", _registry.Write(value.DataType,
            TypedDataObjectConverter.ToObject(value)));

        return node;
    }
}
