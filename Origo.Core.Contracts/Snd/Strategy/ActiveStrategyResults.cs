using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Origo.Core.Snd.Strategy;

/// <summary>
///     Structured outcome returned by active strategies. Formats to the
///     conventional <c>"ok"</c> / <c>"err:&lt;message&gt;"</c> wire form when
///     serialized over JSON or the console bridge.
/// </summary>
[JsonConverter(typeof(ActiveStrategyResultJsonConverter))]
public readonly record struct ActiveStrategyResult
{
    /// <summary>Creates a validated active strategy result.</summary>
    /// <param name="isOk">Whether the strategy invocation succeeded.</param>
    /// <param name="error">
    ///     Failure description when <paramref name="isOk" /> is <c>false</c>;
    ///     must be <c>null</c> when <paramref name="isOk" /> is <c>true</c>.
    /// </param>
    public ActiveStrategyResult(bool isOk, string? error = null)
    {
        if (isOk)
        {
            if (error is not null)
                throw new ArgumentException(
                    "A successful ActiveStrategyResult cannot carry an error message.",
                    nameof(error));
            IsOk = true;
            Error = null;
        }
        else
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(error);
            IsOk = false;
            Error = error;
        }
    }

    /// <summary>Whether the strategy invocation succeeded.</summary>
    public bool IsOk { get; }

    /// <summary>Failure description when <see cref="IsOk" /> is <c>false</c>.</summary>
    public string? Error { get; }

    /// <summary>Creates a successful outcome.</summary>
    public static ActiveStrategyResult Ok() => new(true, null);

    /// <summary>Creates a failed outcome with a non-empty error message.</summary>
    public static ActiveStrategyResult Fail(string error) => new(false, error);

    /// <summary>Returns the conventional wire marker (<c>"ok"</c> or <c>"err:&lt;message&gt;"</c>).</summary>
    public override string ToString() =>
        IsOk ? "ok" : $"err:{(string.IsNullOrWhiteSpace(Error) ? "Unknown error" : Error)}";
}

/// <summary>
///     JSON converter serializing <see cref="ActiveStrategyResult" /> as the
///     conventional <c>"ok"</c> or <c>"err:&lt;message&gt;"</c> wire marker.
/// </summary>
public sealed class ActiveStrategyResultJsonConverter : JsonConverter<ActiveStrategyResult>
{
    /// <inheritdoc />
    public override ActiveStrategyResult Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("ActiveStrategyResult JSON value must be a string.");

        var text = reader.GetString();
        if (string.Equals(text, "ok", StringComparison.Ordinal))
            return ActiveStrategyResult.Ok();

        if (ActiveStrategyResults.TryParseErrorMarker(text, out var message))
            return ActiveStrategyResult.Fail(message);

        throw new JsonException(
            $"Invalid ActiveStrategyResult wire marker '{text ?? "<null>"}'. Expected 'ok' or 'err:<message>'.");
    }

    /// <inheritdoc />
    public override void Write(
        Utf8JsonWriter writer, ActiveStrategyResult value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}

/// <summary>
///     Conventional return values and inspection helpers for active strategies.
///     Subclasses of <see cref="ActiveStrategyJsonBase{TInput}" /> may return
///     <see cref="ActiveStrategyResult" /> or plain strings; callers can inspect
///     either form via <see cref="IsOk(object?)" /> and <see cref="TryGetError" />.
/// </summary>
public static class ActiveStrategyResults
{
    /// <summary>The conventional success marker.</summary>
    public static string Ok() => "ok";

    /// <summary>The conventional error marker, prefixed for caller parsing.</summary>
    public static string Err(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return $"err:{message}";
    }

    /// <summary>
    ///     Returns <c>true</c> when <paramref name="rawResult" /> represents a
    ///     successful outcome (<see cref="ActiveStrategyResult.IsOk" />, <c>"ok"</c>,
    ///     or JSON-encoded <c>"\"ok\""</c>).
    /// </summary>
    public static bool IsOk(object? rawResult)
    {
        if (rawResult is ActiveStrategyResult structured)
            return structured.IsOk;
        var text = UnwrapString(rawResult);
        return string.Equals(text, "ok", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Extracts the error message when <paramref name="rawResult" />
    ///     represents a failed outcome (<see cref="ActiveStrategyResult" /> with
    ///     <c>IsOk == false</c>, <c>"err:..."</c>, or JSON-encoded <c>"\"err:...\""</c>).
    /// </summary>
    public static bool TryGetError(object? rawResult, [NotNullWhen(true)] out string? error)
    {
        if (rawResult is ActiveStrategyResult structured)
        {
            if (!structured.IsOk)
            {
                error = string.IsNullOrWhiteSpace(structured.Error) ? "Unknown error" : structured.Error;
                return true;
            }
            error = null;
            return false;
        }

        return TryParseErrorMarker(UnwrapString(rawResult), out error);
    }

    internal static bool TryParseErrorMarker(string? text, [NotNullWhen(true)] out string? error)
    {
        if (text is not null && text.StartsWith("err:", StringComparison.Ordinal))
        {
            var message = text[4..];
            if (!string.IsNullOrWhiteSpace(message))
            {
                error = message;
                return true;
            }
        }

        error = null;
        return false;
    }

    private static string? UnwrapString(object? raw)
    {
        if (raw is not string s)
            return null;
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
        {
            try
            {
                return JsonSerializer.Deserialize<string>(s);
            }
            catch (JsonException)
            {
                return s;
            }
        }
        return s;
    }
}
