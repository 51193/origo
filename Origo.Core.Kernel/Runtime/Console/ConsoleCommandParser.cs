using System;
using System.Collections.Generic;
using System.Text;

namespace Origo.Core.Runtime.Console;

/// <summary>
///     Parses a single line of text into a <see cref="CommandInvocation" />.
///     A command name with no subsequent tokens is also valid (argument constraints are validated
///     independently by each <see cref="IConsoleCommandHandler" />).
///     Supports positional arguments (including double-quoted strings with <c>\"</c>/<c>\\</c> escapes
///     and later positional values containing <c>=</c> such as <c>bb_set system query a=1</c>),
///     or named arguments when the first argument starts with an unquoted <c>key=value</c>
///     (including quoted values such as <c>spawn name="hero 1" template=orc</c>).
/// </summary>
internal static class ConsoleCommandParser
{
    /// <summary>
    ///     Parses a console line into a <see cref="CommandInvocation" />.
    ///     Returns false with an error message for empty/blank input or malformed quotes/named arguments.
    /// </summary>
    public static bool TryParse(string line, out CommandInvocation? invocation, out string? error)
    {
        invocation = null;
        error = null;

        if (string.IsNullOrWhiteSpace(line))
        {
            error = "Empty command.";
            return false;
        }

        if (!TryTokenize(line, out var tokens, out error))
            return false;

        if (tokens.Count == 0)
        {
            error = "Empty command.";
            return false;
        }

        var command = tokens[0].Text;
        if (string.IsNullOrWhiteSpace(command))
        {
            error = "Empty command.";
            return false;
        }
        var rest = tokens.Count > 1 ? tokens.GetRange(1, tokens.Count - 1) : [];

        if (StartsWithNamedArgument(rest))
            return TryParseNamed(command, rest, out invocation, out error);

        var positional = new List<string>(rest.Count);
        foreach (var token in rest)
            positional.Add(token.Text);

        invocation = new CommandInvocation
        {
            Command = command,
            PositionalArgs = positional,
            NamedArgs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        };
        return true;
    }

    private readonly record struct ParsedToken(string Text, int UnquotedEqualsIndex);

    private static bool StartsWithNamedArgument(List<ParsedToken> tokens)
    {
        if (tokens.Count == 0)
            return false;
        var eq = tokens[0].UnquotedEqualsIndex;
        return eq == 0 || (eq > 0 && IsValidNamedArgumentKey(tokens[0].Text, eq));
    }

    private static bool TryParseNamed(string command, List<ParsedToken> rest,
        out CommandInvocation? invocation, out string? error)
    {
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in rest)
        {
            var t = token.Text;
            var eq = token.UnquotedEqualsIndex;
            if (eq <= 0 || eq == t.Length - 1 || !IsValidNamedArgumentKey(t, eq))
            {
                invocation = null;
                error = $"Invalid named argument '{t}'. Expected key=value.";
                return false;
            }

            var key = t[..eq].Trim();
            var value = t[(eq + 1)..];
            if (key.Length == 0 || value.Length == 0)
            {
                invocation = null;
                error = $"Invalid named argument '{t}'. Key and value cannot be empty.";
                return false;
            }

            if (named.ContainsKey(key))
            {
                invocation = null;
                error = $"Duplicate named argument '{key}'. Each argument may be specified only once.";
                return false;
            }

            named[key] = value;
        }

        invocation = new CommandInvocation
        {
            Command = command,
            PositionalArgs = [],
            NamedArgs = named
        };
        error = null;
        return true;
    }

    private static bool TryTokenize(string line, out List<ParsedToken> tokens, out string? error)
    {
        tokens = [];
        error = null;
        var sb = new StringBuilder();
        var inQuotes = false;
        var quoteClosed = false;
        var tokenStarted = false;
        var unquotedEqualsIndex = -1;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '\\' && i + 1 < line.Length && line[i + 1] is '"' or '\\')
                {
                    sb.Append(line[++i]);
                }
                else if (ch == '"')
                {
                    inQuotes = false;
                    quoteClosed = true;
                }
                else
                {
                    sb.Append(ch);
                }

                continue;
            }

            if (ch is ' ' or '\t')
            {
                if (tokenStarted)
                {
                    tokens.Add(new ParsedToken(sb.ToString(), unquotedEqualsIndex));
                    sb.Clear();
                    tokenStarted = false;
                    quoteClosed = false;
                    unquotedEqualsIndex = -1;
                }

                continue;
            }

            if (quoteClosed)
            {
                error = "Unexpected characters after closing quote.";
                return false;
            }

            if (ch == '"' && (!tokenStarted || IsNamedArgumentQuoteStart(tokens, sb, unquotedEqualsIndex)))
            {
                inQuotes = true;
                tokenStarted = true;
                continue;
            }

            if (ch == '=' && unquotedEqualsIndex < 0)
                unquotedEqualsIndex = sb.Length;

            sb.Append(ch);
            tokenStarted = true;
        }

        if (inQuotes)
        {
            error = "Unterminated quoted argument.";
            return false;
        }

        if (tokenStarted)
            tokens.Add(new ParsedToken(sb.ToString(), unquotedEqualsIndex));

        return true;
    }

    private static bool IsNamedArgumentQuoteStart(
        List<ParsedToken> tokens, StringBuilder currentToken, int unquotedEqualsIndex)
    {
        if (unquotedEqualsIndex <= 0 || currentToken.Length != unquotedEqualsIndex + 1)
            return false;

        // Only token #1 (the first argument) or subsequent tokens when token #1
        // is already a valid named argument may open a quoted named-arg value.
        // Positional arguments such as JSON payloads containing `="` or
        // `bb_set system expr x="1"` stay verbatim.
        if (tokens.Count == 0)
            return false;
        if (tokens.Count > 1 && !(tokens[1].UnquotedEqualsIndex > 0
                && IsValidNamedArgumentKey(tokens[1].Text, tokens[1].UnquotedEqualsIndex)))
            return false;

        return IsValidNamedArgumentKey(currentToken, unquotedEqualsIndex);
    }

    private static bool IsValidNamedArgumentKey(string text, int length)
    {
        if (length <= 0)
            return false;
        for (var i = 0; i < length; i++)
        {
            var c = text[i];
            if (!(char.IsLetterOrDigit(c) || c is '_' or '-' or '.'))
                return false;
        }

        return true;
    }

    private static bool IsValidNamedArgumentKey(StringBuilder sb, int length)
    {
        if (length <= 0)
            return false;
        for (var i = 0; i < length; i++)
        {
            var c = sb[i];
            if (!(char.IsLetterOrDigit(c) || c is '_' or '-' or '.'))
                return false;
        }

        return true;
    }
}
