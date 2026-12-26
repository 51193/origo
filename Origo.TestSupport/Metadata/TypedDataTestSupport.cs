using System;
using System.Reflection;
using Origo.Core.Snd.Metadata;

namespace Origo.TestSupport;

/// <summary>
///     Test-side reset for the process-wide TypedData kind registry and the
///     layered adapter registration handlers. The registry array is internal
///     and therefore directly writable via InternalsVisibleTo; the private
///     static handler array fields are reset through reflection so
///     production code carries no test-only reset hook (see META-TEST §8/§9).
///     Call only while test parallelization is disabled; the reset is not
///     synchronized with a concurrent registration.
/// </summary>
internal static class TypedDataTestSupport
{
    private static readonly FieldInfo _kindResolverHandlersField =
        typeof(TypedDataLayeredRegistry).GetField(
            "_kindResolverHandlers", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException(
            "TypedDataLayeredRegistry._kindResolverHandlers not found; update the test-support reset.");

    private static readonly FieldInfo _fromObjectHandlersField =
        typeof(TypedDataLayeredRegistry).GetField(
            "_fromObjectHandlers", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException(
            "TypedDataLayeredRegistry._fromObjectHandlers not found; update the test-support reset.");

    private static readonly FieldInfo _toObjectHandlersField =
        typeof(TypedDataLayeredRegistry).GetField(
            "_toObjectHandlers", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException(
            "TypedDataLayeredRegistry._toObjectHandlers not found; update the test-support reset.");

    private static readonly FieldInfo _equalsHandlersField =
        typeof(TypedDataLayeredRegistry).GetField(
            "_equalsHandlers", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException(
            "TypedDataLayeredRegistry._equalsHandlers not found; update the test-support reset.");

    private static readonly FieldInfo _getHashCodeHandlersField =
        typeof(TypedDataLayeredRegistry).GetField(
            "_getHashCodeHandlers", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException(
            "TypedDataLayeredRegistry._getHashCodeHandlers not found; update the test-support reset.");

    internal static void ResetKindRegistry()
    {
        Array.Clear(TypedData.KindTypeMap, 0, TypedData.KindTypeMap.Length);
        Array.Clear(TypedData.KindInlineMap, 0, TypedData.KindInlineMap.Length);
        _kindResolverHandlersField.SetValue(null, null);
        _fromObjectHandlersField.SetValue(null, null);
        _toObjectHandlersField.SetValue(null, null);
        _equalsHandlersField.SetValue(null, null);
        _getHashCodeHandlersField.SetValue(null, null);
        TypedDataHomeKindRegistration.Initialize();
    }
}
