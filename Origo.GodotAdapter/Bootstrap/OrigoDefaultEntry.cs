using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.DataSource;
using Origo.Core.Snd;

namespace Origo.GodotAdapter.Bootstrap;

/// <summary>
///     Default program entry node. Inherits <see cref="OrigoAutoHost" /> to gain runtime self-binding capability,
///     and delegates automatic initialization orchestration to the Core layer's <c>ISndContext.Bootstrap</c>.
///     The Adapter layer only provides Godot-specific I/O implementations and engine assembly filtering prefixes,
///     containing no orchestration logic.
/// </summary>
[GlobalClass]
public partial class OrigoDefaultEntry : OrigoAutoHost
{
    private static readonly string[] _godotSkipPrefixes = ["Godot", "GodotSharp"];

    /// <summary>
    ///     The unified SND context created during <see cref="_Ready" /> and
    ///     exposed to presentation/game code after bootstrap. This is the
    ///     same facade passed to
    ///     <see cref="ConfigureSaveMetadataContributors" />.
    /// </summary>
    public ISndContext Context { get; private set; } = null!;

    /// <summary>Path to the entry config file (levels-structured <c>entry.json</c>).</summary>
    [Export] public string ConfigPath { get; set; } = "res://origo/entry/entry.json";

    /// <summary>Scene alias mapping file path; loaded during <see cref="ISndContext.Bootstrap" />.</summary>
    [Export] public string SceneAliasMapPath { get; set; } = "res://origo/maps/scene_aliases.map";

    /// <summary>SND template mapping file path; loaded during <see cref="ISndContext.Bootstrap" />.</summary>
    [Export] public string SndTemplateMapPath { get; set; } = "res://origo/maps/snd_templates.map";

    /// <summary>Root directory for runtime saves.</summary>
    [Export] public string SaveRootPath { get; set; } = "user://origo_saves";

    /// <summary>Root directory for the initial (res://) saves.</summary>
    [Export] public string InitialSaveRootPath { get; set; } = "res://origo/initial";

    /// <summary>Whether to auto-discover strategy types during <see cref="ISndContext.Bootstrap" />.</summary>
    [Export] public bool AutoDiscoverStrategies { get; set; } = true;

    /// <summary>
    ///     Called after <see cref="OrigoAutoHost.Runtime" /> is created and before
    ///     <see cref="ISndContext.Bootstrap" /> seals strategy registration. Override to
    ///     register strategies manually. Manual registration requires
    ///     <see cref="AutoDiscoverStrategies" /> to be disabled: discovery registers
    ///     every annotated type in the scanned assemblies and rejects the duplicate
    ///     index, including a type whose constructor cannot be used.
    /// </summary>
    /// <param name="world">The world whose strategy registry is still open for registration.</param>
    protected virtual void ConfigureStrategies(ISndWorldAccess world)
    {
        ArgumentNullException.ThrowIfNull(world);
    }

    /// <summary>
    ///     Called after <see cref="ISndContext" /> is created and bound to <c>GodotSndManager</c>;
    ///     subclasses can override and register display <c>meta.map</c> contributors via
    ///     <c>context.Persistence.Save.RegisterSaveMetaContributor(ISaveMetaContributor)</c> or
    ///     <c>context.Persistence.Save.RegisterSaveMetaContributor(Func&lt;SaveMetaBuildContext, IReadOnlyDictionary&lt;string, string&gt;&gt;)</c>.
    /// </summary>
    protected virtual void ConfigureSaveMetadataContributors(ISndContext context)
    {
    }

    /// <summary>
    ///     Handles window-close notifications while the scene tree is still
    ///     live so entity <c>BeforeQuit</c> hooks observe valid in-tree Godot
    ///     nodes before bottom-up <c>_ExitTree</c> tears down child nodes.
    ///     Skipped when <see cref="SceneTree.AutoAcceptQuit" /> is <c>false</c>
    ///     so games implementing a cancelable confirmation dialog retain control
    ///     of when to invoke <see cref="ISndContext.Shutdown" />.
    /// </summary>
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && IsInsideTree() && GetTree().AutoAcceptQuit)
        {
            try
            {
                Context?.Shutdown();
            }
            catch (Exception ex)
            {
                GD.PushError($"Origo context shutdown during WM close request failed: {ex.Message}");
            }
        }

        base._Notification(what);
    }

    /// <summary>
    ///     Idempotent scene-tree-exit backstop: stop the framework progress run
    ///     if neither <see cref="_Notification" /> nor the child GodotSndManager's
    ///     <c>_ExitTree</c> already did so.
    /// </summary>
    public override void _ExitTree()
    {
        try
        {
            Context?.Shutdown();
        }
        catch (Exception ex)
        {
            // Exit cleanup must not prevent the rest of the Godot tree from
            // being freed; the shutdown failure is still reported.
            GD.PushError($"Origo context shutdown during _ExitTree failed: {ex.Message}");
        }

        base._ExitTree();
    }

    /// <summary>
    ///     Returns additional assemblies that must be scanned during automatic
    ///     strategy discovery even if the CLR has not loaded them into the
    ///     current <see cref="AppDomain" /> yet (for example, a separate pure-C#
    ///     gameplay logic assembly). Override in subclasses instead of touching
    ///     strategy types imperatively in <see cref="_Ready" />.
    /// </summary>
    protected virtual IEnumerable<Assembly> GetAdditionalDiscoveryAssemblies() => [];

    /// <summary>
    ///     Custom type converter registration hook. Called during
    ///     <see cref="ISndContext.Bootstrap" />, before strategy discovery.
    ///     Override this method to register custom <see cref="DataSourceConverter{T}" />,
    ///     ensuring custom types are available before strategy auto-discovery, template loading,
    ///     and entry save loading.
    /// </summary>
    protected virtual void RegisterCustomConverters(DataSourceConverterRegistry registry)
    {
    }
}
