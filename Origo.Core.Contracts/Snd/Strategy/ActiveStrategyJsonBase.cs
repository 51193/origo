using System;
using System.Text.Json;
using Origo.Core.Abstractions.Entity;

namespace Origo.Core.Snd.Strategy;

/// <summary>
///     Base class for active strategies that accept either a strongly-typed
///     <typeparamref name="TInput" /> instance directly (in-process C# callers)
///     or a JSON string payload (console/bridge callers) through
///     <c>InvokeStrategy(string strategyIndex, object? input = null)</c>.
///     <para>
///         Invalid or non-JSON input yields the conventional error result
///         <c>"err:Invalid request"</c> instead of throwing.
///     </para>
/// </summary>
/// <typeparam name="TInput">
///     The strongly-typed input payload type. Note that <see cref="string" />
///     inputs are always parsed as JSON text, so a strategy with
///     <typeparamref name="TInput" /> equal to <see cref="string" /> expects a
///     JSON-quoted string literal (for example, <c>"\"hello\""</c>).
/// </typeparam>
public abstract class ActiveStrategyJsonBase<TInput> : ActiveStrategyBase
{
    /// <summary>
    ///     Executes the strategy with a strongly-typed input. Null input
    ///     (invoked without input) surfaces as <c>default(TInput)</c>.
    /// </summary>
    protected abstract object? Execute(ISndEntity entity, IStrategyContext ctx, TInput input);

    /// <summary>
    ///     Dispatches direct <typeparamref name="TInput" /> instances or parsed
    ///     JSON string inputs to <see cref="Execute" /> and formats the result.
    /// </summary>
    public sealed override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);

        if (input is null)
            return JsonSerializer.Serialize(Execute(entity, ctx, default!));

        // Direct in-process strongly-typed invocation avoids JSON round-trip overhead.
        // Always check `input is not string` (not just `typeof(TInput) != typeof(string)`)
        // so `ActiveStrategyJsonBase<object>` or interfaces implemented by string still
        // deserialize incoming JSON strings instead of passing raw JSON text through.
        if (input is not string && input is TInput directInput)
            return JsonSerializer.Serialize(Execute(entity, ctx, directInput));

        if (input is not string json)
            return JsonSerializer.Serialize(ActiveStrategyResults.Err("Invalid request"));

        TInput? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<TInput>(json);
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(ActiveStrategyResults.Err("Invalid request"));
        }

        return JsonSerializer.Serialize(Execute(entity, ctx, parsed ?? default!));
    }
}
