using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Origo.SourceGeneration;

public sealed partial class TypedDataGenerator
{
    private static void GenerateTypedDataFactory(SourceBuilder sb, List<InlineTypeInfo> types)
    {
        sb.AppendLine("internal static class TypedDataFactory<T>");
        sb.AppendLine("{");
        sb.AppendLine("    private sealed class AdapterKindCache(Func<Type, byte>[] handlers, byte kind)");
        sb.AppendLine("    {");
        sb.AppendLine("        public readonly Func<Type, byte>[] Handlers = handlers;");
        sb.AppendLine("        public readonly byte Kind = kind;");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    private static AdapterKindCache? _adapterKindCache;");
        sb.AppendLine();
        sb.AppendLine("    [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine("    private static byte GetCachedAdapterKind()");
        sb.AppendLine("    {");
        sb.AppendLine("        var handlers = TypedDataLayeredRegistry.KindResolverHandlers;");
        sb.AppendLine("        if (handlers is null) return 0;");
        sb.AppendLine("        var cache = System.Threading.Volatile.Read(ref _adapterKindCache);");
        sb.AppendLine("        if (cache is not null && ReferenceEquals(cache.Handlers, handlers)) return cache.Kind;");
        sb.AppendLine("        return RefreshAdapterKindCache(handlers);");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    private static byte RefreshAdapterKindCache(Func<Type, byte>[] handlers)");
        sb.AppendLine("    {");
        sb.AppendLine("        byte resolved = 0;");
        sb.AppendLine("        for (var i = 0; i < handlers.Length; i++)");
        sb.AppendLine("        {");
        sb.AppendLine("            var kind = handlers[i](typeof(T));");
        sb.AppendLine("            if (kind != 0)");
        sb.AppendLine("            {");
        sb.AppendLine("                resolved = kind;");
        sb.AppendLine("                break;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        System.Threading.Volatile.Write(ref _adapterKindCache, new AdapterKindCache(handlers, resolved));");
        sb.AppendLine("        return resolved;");
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine("    public static TypedData Create(T value)");
        sb.AppendLine("    {");

        foreach (var t in types)
        {
            var clrName = t.ClrTypeName;

            sb.AppendLine($"        if (typeof(T) == typeof({clrName}))");
            sb.AppendLine("        {");

            if (t.IsReferenceType)
            {
                sb.AppendLine($"            return new TypedData({t.KindValue}, 0, value);");
            }
            else
            {
                var localType = t.ClrTypeName;
                var extractExpr = InlineTypeExprs.FactoryExtractExpr(t);
                sb.AppendLine($"            {localType} local = {extractExpr};");
                sb.AppendLine($"            return new TypedData({t.KindValue}, {InlineTypeExprs.Pack(t, "local")}, null);");
            }

            sb.AppendLine("        }");
        }

        sb.AppendLine("        var kind = GetCachedAdapterKind();");
        sb.AppendLine("        if (kind != 0)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (InlineBits16.CanInline<T>() && System.Threading.Volatile.Read(ref TypedData.KindInlineMap[kind]))");
        sb.AppendLine("                return new TypedData(kind, InlineBits16.FromValue(value), null);");
        sb.AppendLine("            var result = TypedDataObjectConverter.FromObject(kind, value!);");
        sb.AppendLine("            return new TypedData(kind, result.inlineBits, result.refValue);");
        sb.AppendLine("        }");
        sb.AppendLine("        if (value is not null)");
        sb.AppendLine("        {");
        sb.AppendLine("            var runtimeType = value.GetType();");
        sb.AppendLine("            if (runtimeType != typeof(T))");
        sb.AppendLine("            {");
        sb.AppendLine("                var runtimeKind = TypedDataTypeMap.GetKindForType(runtimeType);");
        sb.AppendLine("                if (runtimeKind != 0)");
        sb.AppendLine("                {");
        sb.AppendLine("                    var runtimeResult = TypedDataObjectConverter.FromObject(runtimeKind, value);");
        sb.AppendLine("                    return new TypedData(runtimeKind, runtimeResult.inlineBits, runtimeResult.refValue);");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        return new TypedData(TypedData.UnregisteredKind, 0, value);");
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    [MethodImpl(MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine("    public static bool TryExtract(TypedData source, out T value)");
        sb.AppendLine("    {");

        foreach (var t in types)
        {
            var clrName = t.ClrTypeName;

            sb.AppendLine($"        if (typeof(T) == typeof({clrName}))");
            sb.AppendLine("        {");
            sb.AppendLine($"            if (source._kind == {t.KindValue})");
            sb.AppendLine("            {");

            if (t.IsReferenceType)
            {
                // Reinterpret instead of casting: the kind guard already
                // guarantees the reference type, and a castclass would block
                // JIT elimination of the null check (see baseline docs).
                sb.AppendLine("                object? rawRef = source._ref;");
                sb.AppendLine("                value = Unsafe.As<object?, T>(ref rawRef)!;");
                sb.AppendLine("                return true;");
            }
            else
            {
                var localType = t.ClrTypeName;
                sb.AppendLine($"                {localType} local = {InlineTypeExprs.Unpack(t, "source._inline.Lo")};");
                sb.AppendLine($"                value = Unsafe.As<{localType}, T>(ref local);");
                sb.AppendLine("                return true;");
            }

            sb.AppendLine("            }");
            sb.AppendLine("            if (source._kind == TypedData.UnregisteredKind && source._ref is T unregisteredMatch)");
            sb.AppendLine("            {");
            sb.AppendLine("                value = unregisteredMatch;");
            sb.AppendLine("                return true;");
            sb.AppendLine("            }");
            sb.AppendLine("            value = default!;");
            sb.AppendLine("            return false;");
            sb.AppendLine("        }");
        }

        sb.AppendLine("        if (InlineBits16.CanInline<T>())");
        sb.AppendLine("        {");
        sb.AppendLine("            var adapterKind = GetCachedAdapterKind();");
        sb.AppendLine("            if (adapterKind != 0 && source._kind == adapterKind && System.Threading.Volatile.Read(ref TypedData.KindInlineMap[adapterKind]))");
        sb.AppendLine("            {");
        sb.AppendLine("                value = source._inline.ToValue<T>();");
        sb.AppendLine("                return true;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        if (source._ref is T directRef) { value = directRef; return true; }");
        sb.AppendLine("        if (source._ref is null && source._kind != 0 && source._kind != TypedData.UnregisteredKind)");
        sb.AppendLine("        {");
        sb.AppendLine("            var kindType = System.Threading.Volatile.Read(ref TypedData.KindTypeMap[source._kind]);");
        sb.AppendLine("            if (kindType is not null)");
        sb.AppendLine("            {");
        sb.AppendLine("                if (!kindType.IsValueType && typeof(T).IsAssignableFrom(kindType))");
        sb.AppendLine("                {");
        sb.AppendLine("                    value = default!;");
        sb.AppendLine("                    return true;");
        sb.AppendLine("                }");
        sb.AppendLine("                var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);");
        sb.AppendLine("                if (targetType.IsAssignableFrom(kindType))");
        sb.AppendLine("                {");
        sb.AppendLine("                    var obj = TypedDataObjectConverter.ToObject(source);");
        sb.AppendLine("                    if (obj is T t1) { value = t1; return true; }");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        value = default!;");
        sb.AppendLine("        return false;");
        sb.AppendLine("    }");

        sb.AppendLine("}");
    }
}
