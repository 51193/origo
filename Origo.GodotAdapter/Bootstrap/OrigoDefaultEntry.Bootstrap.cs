using System;
using System.Collections.Generic;
using System.Reflection;
using Origo.Core;
using Origo.Core.Snd;
using Origo.GodotAdapter.Console;

namespace Origo.GodotAdapter.Bootstrap;

/// <summary>
///     Bootstrap partial for <see cref="OrigoDefaultEntry" />:
///     registers Godot-specific console command handlers (tree_debug,
///     press_button, camera_view) after the runtime and SndContext
///     are initialized.
/// </summary>
public partial class OrigoDefaultEntry
{
    /// <summary>
    ///     Godot lifecycle entry: creates the <see cref="ISndContext" /> through the adapter
    ///     kernel port, binds it to the manager, then delegates the full startup flow to
    ///     <see cref="ISndContext.Bootstrap" />.
    /// </summary>
    public override void _Ready()
    {
        try
        {
            base._Ready();

            ConfigureStrategies(Runtime.SndWorld);

            RegisterConsoleCommandHandlers();

            IReadOnlyList<Assembly>? additionalDiscoveryAssemblies = null;
            if (AutoDiscoverStrategies)
            {
                var assemblies = GetAdditionalDiscoveryAssemblies()
                    ?? throw new InvalidOperationException(
                        "GetAdditionalDiscoveryAssemblies() must not return null.");
                additionalDiscoveryAssemblies = [.. assemblies];
            }

            var context = CreateSndContext(new OrigoHostOptions
            {
                Meta = Runtime.Meta,
                SaveRootPath = SaveRootPath,
                InitialSaveRootPath = InitialSaveRootPath,
                EntryConfigPath = ConfigPath,
                AutoDiscoverStrategies = AutoDiscoverStrategies,
                DiscoverySkipPrefixes = AutoDiscoverStrategies ? _godotSkipPrefixes : null,
                AdditionalDiscoveryAssemblies = additionalDiscoveryAssemblies,
                SceneAliasMapPath = SceneAliasMapPath,
                SndTemplateMapPath = SndTemplateMapPath,
                ConfigureConverters = RegisterCustomConverters,
            });

            Context = context;
            ConfigureSaveMetadataContributors(context);

            // Delegate to Core to execute the complete startup flow: strategy discovery → alias/template loading → entry save
            context.Bootstrap();
        }
        catch
        {
            Context = null!;
            MarkBootstrapFailed();
            throw;
        }
    }

    private void RegisterConsoleCommandHandlers()
    {
        Runtime.RegisterConsoleCommandHandler(new PressButtonCommandHandler(Runtime));
        Runtime.RegisterConsoleCommandHandler(new TreeDebugCommandHandler(Runtime));
        Runtime.RegisterConsoleCommandHandler(new CameraViewCommandHandler(Runtime));
    }
}
