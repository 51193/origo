using System;
using System.Globalization;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Utility;

namespace Origo.Core.Runtime.Console;

/// <summary>
///     Shared utilities for console command handlers: entity lookup,
///     blackboard layer resolution, and type-inferred data setting.
/// </summary>
internal static class ConsoleCommandHelper
{
    public static bool TryFindEntity(
        OrigoRuntime runtime,
        string entityName,
        out ISndEntity? entity,
        out string? errorMessage)
    {
        entity = runtime.SessionManager.ForegroundSession?.FindByName(entityName.Trim());
        if (entity is null)
        {
            errorMessage = $"Entity '{entityName}' not found.";
            return false;
        }

        errorMessage = null;
        return true;
    }

    public static bool TryResolveBlackboardLayer(
        OrigoRuntime runtime,
        string layer,
        out IBlackboard? blackboard,
        out string? errorMessage)
    {
        switch (layer.Trim().ToLowerInvariant())
        {
            case "system":
                blackboard = runtime.SystemBlackboard;
                errorMessage = null;
                return true;
            case "progress":
                blackboard = runtime.ActiveProgressBlackboard;
                if (blackboard is null)
                {
                    errorMessage = "No active progress blackboard.";
                    return false;
                }

                errorMessage = null;
                return true;
            case "session":
                blackboard = runtime.SessionManager.ForegroundSession?.SessionBlackboard;
                if (blackboard is null)
                {
                    errorMessage = "No active foreground session blackboard.";
                    return false;
                }

                errorMessage = null;
                return true;
            default:
                blackboard = null;
                errorMessage = $"Unsupported blackboard layer '{layer}'. Expected 'system', 'progress', or 'session'.";
                return false;
        }
    }

    public static bool TrySetDataPreservingExistingType(
        ISndEntity entity, string key, string raw, out string? errorMessage)
    {
        var (existing, existingObj) = entity.TryGetData<object>(key);
        if (existing && existingObj != null)
        {
            var targetType = existingObj.GetType();
            if (TrySetByExistingType(entity, key, raw, targetType))
            {
                errorMessage = null;
                return true;
            }

            errorMessage = $"Cannot parse '{raw}' as {targetType.Name} for key '{key}'.";
            return false;
        }

        ValueInference.SetData(entity, key, raw);
        errorMessage = null;
        return true;
    }

    private static bool TrySetByExistingType(ISndEntity entity, string key, string raw, Type targetType)
    {
        if (targetType == typeof(int) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv))
        {
            entity.SetData(key, iv);
            return true;
        }

        if (targetType == typeof(long) && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lv))
        {
            entity.SetData(key, lv);
            return true;
        }

        if (targetType == typeof(float)
            && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var fv)
            && float.IsFinite(fv))
        {
            entity.SetData(key, fv);
            return true;
        }

        if (targetType == typeof(bool) && bool.TryParse(raw, out var bv))
        {
            entity.SetData(key, bv);
            return true;
        }

        if (targetType == typeof(string))
        {
            entity.SetData(key, raw);
            return true;
        }

        return false;
    }
}
