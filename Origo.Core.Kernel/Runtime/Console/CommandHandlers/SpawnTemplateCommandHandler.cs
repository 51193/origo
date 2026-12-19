using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Console;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;

namespace Origo.Core.Runtime.Console.CommandHandlers;

/// <summary><c>spawn &lt;name&gt; &lt;template&gt;</c> — spawn an SND entity from a template.</summary>
internal sealed class SpawnTemplateCommandHandler : ConsoleCommandHandlerBase
{
    private readonly OrigoRuntime _runtime;

    public SpawnTemplateCommandHandler(OrigoRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        _runtime = runtime;
    }

    public override string Name => "spawn";
    public override string HelpText => "spawn <name> <template> — spawn an SND entity from a template. Accepts positional or named arguments name=... template=...";
    public override int MinPositionalArgs => 0;
    public override int MaxPositionalArgs => 2;
    protected override bool AllowNamedArgs => true;

    protected override bool ExecuteCore(
        CommandInvocation invocation,
        IConsoleOutputChannel outputChannel,
        out string? errorMessage)
    {
        if (!TryGetSpawnArgs(invocation, out var entityName, out var templateKey, out var err))
        {
            errorMessage = err;
            return false;
        }

        SndMetaData template;
        try
        {
            template = _runtime.SndWorld.ResolveTemplate(templateKey);
        }
        catch (KeyNotFoundException ex)
        {
            // A mistyped template alias is a user input error: report it as a
            // command error (matching bb_get's unknown-layer handling)
            // instead of throwing through the frame loop.
            errorMessage = ex.Message;
            return false;
        }
        catch (InvalidOperationException ex)
        {
            errorMessage = ex.Message;
            return false;
        }

        template.Name = entityName;

        var session = _runtime.SessionManager.ForegroundSession;
        if (session is null)
        {
            errorMessage = "No foreground session — cannot spawn entities.";
            return false;
        }

        // A duplicate display name is a user-input error, not a framework
        // failure. Check it here instead of catching around Spawn, so a
        // throwing AfterSpawn hook still propagates as a real strategy bug.
        if (session.FindByName(entityName) is not null)
        {
            errorMessage = $"Entity '{entityName}' already exists in the foreground session.";
            return false;
        }

        session.Spawn(template);

        var msg = $"Spawned '{entityName}' from template '{templateKey}'.";
        outputChannel.Publish(msg);
        errorMessage = null;
        return true;
    }

    private static bool TryGetSpawnArgs(
        CommandInvocation invocation,
        out string entityName,
        out string templateKey,
        out string? error)
    {
        entityName = string.Empty;
        templateKey = string.Empty;

        if (invocation.NamedArgs.Count > 0)
            return TryParseNamedSpawnArgs(invocation, out entityName, out templateKey, out error);

        if (invocation.PositionalArgs.Count != 2)
        {
            error = "Usage: spawn <name> <template>  OR  spawn name=<name> template=<template>";
            return false;
        }

        return TryParsePositionalSpawnArgs(invocation, out entityName, out templateKey, out error);
    }

    private static bool TryParseNamedSpawnArgs(
        CommandInvocation invocation,
        out string entityName,
        out string templateKey,
        out string? error)
    {
        if (invocation.PositionalArgs.Count > 0)
        {
            entityName = string.Empty;
            templateKey = string.Empty;
            error = "Cannot mix named and positional arguments for 'spawn'.";
            return false;
        }

        foreach (var key in invocation.NamedArgs.Keys)
        {
            if (!string.Equals(key, "name", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, "template", StringComparison.OrdinalIgnoreCase))
            {
                entityName = string.Empty;
                templateKey = string.Empty;
                error = $"Unknown named argument '{key}' for 'spawn'. Expected 'name' and 'template'.";
                return false;
            }
        }

        if (!invocation.NamedArgs.TryGetValue("name", out var n) ||
            string.IsNullOrWhiteSpace(n))
        {
            entityName = string.Empty;
            templateKey = string.Empty;
            error = "Missing or invalid 'name=' for 'spawn'.";
            return false;
        }

        if (!invocation.NamedArgs.TryGetValue("template", out var t) ||
            string.IsNullOrWhiteSpace(t))
        {
            entityName = string.Empty;
            templateKey = string.Empty;
            error = "Missing or invalid 'template=' for 'spawn'.";
            return false;
        }

        entityName = n.Trim();
        templateKey = t.Trim();
        error = null;
        return true;
    }

    private static bool TryParsePositionalSpawnArgs(
        CommandInvocation invocation,
        out string entityName,
        out string templateKey,
        out string? error)
    {
        entityName = invocation.PositionalArgs[0].Trim();
        templateKey = invocation.PositionalArgs[1].Trim();

        if (string.IsNullOrWhiteSpace(entityName) || string.IsNullOrWhiteSpace(templateKey))
        {
            error = "Name and template must be non-empty.";
            return false;
        }

        error = null;
        return true;
    }
}
