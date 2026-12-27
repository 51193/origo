using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Godot;
using Origo.Core.DataSource;
using Origo.Core.Save.Meta;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.GodotAdapter.Bootstrap;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Root Godot entry for the 3D Match-3 demo. Configures Origo paths,
///     registers save metadata contributors and custom console commands,
///     and attaches the 3D raycast input controller and HUD.
/// </summary>
public partial class Match3Entry : OrigoDefaultEntry
{
    public const string SaveRoot = "user://match3_demo_saves";
    public const string AutoSaveId = "auto";

    /// <inheritdoc />
    public override void _Ready()
    {
        ConfigPath = "res://Origo/entry/entry.json";
        SceneAliasMapPath = "res://Origo/maps/scene_aliases.map";
        SndTemplateMapPath = "res://Origo/maps/snd_templates.map";
        InitialSaveRootPath = "res://Origo/initial";
        SaveRootPath = SaveRoot;
        SystemBlackboardSaveRoot = "user://match3_demo_system";

        base._Ready();

        Runtime.RegisterConsoleCommandHandler(new Match3SwapCommandHandler(Runtime));
        Runtime.RegisterConsoleCommandHandler(new Match3SpecialCommandHandler(Runtime));
        Runtime.RegisterConsoleCommandHandler(new Match3BoardCommandHandler(Runtime));

        AddChild(new Match3TelemetryRecorder());
        AddChild(new Match3AudioManager());
        var inputController = new Match3InputController(this);
        AddChild(inputController);
        AddChild(new Match3EffectsController(this));
        AddChild(new DiegeticMainMenuController(this, inputController));
        AddChild(new BattleArenaRenderer(this));
        AddChild(new ShopBox3DRenderer(this));
        AddChild(new Match3Hud(this, inputController));

        if (string.Equals(OS.GetEnvironment("ORIGO_MATCH3_SMOKE"), "1", StringComparison.Ordinal))
            AddChild(new Match3SmokeRunner(this));

        var auditDir = OS.GetEnvironment("ORIGO_MATCH3_VISUAL_AUDIT_DIR");
        if (!string.IsNullOrWhiteSpace(auditDir))
            AddChild(new Match3VisualAuditRunner(this, auditDir));
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        base._ExitTree();
        TileVfxLibrary.ClearCache();
        BattleVfxLibrary.ClearCache();
        GemMeshLibrary.ClearCache();
        GothicCharacterFactory.ClearCache();
    }

    /// <inheritdoc />
    protected override IEnumerable<Assembly> GetAdditionalDiscoveryAssemblies() =>
        [typeof(BoardControllerStrategy).Assembly];

    /// <inheritdoc />
    protected override void ConfigureStartupRegistry(
        TypeStringMapping typeMapping,
        DataSourceConverterRegistry converterRegistry)
    {
        base.ConfigureStartupRegistry(typeMapping, converterRegistry);
        SndDataModelRegistration.RegisterFromAssembly(
            typeof(StageRewardSummary).Assembly,
            typeMapping,
            converterRegistry);
    }

    /// <inheritdoc />
    protected override void ConfigureSaveMetadataContributors(ISndContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Persistence.Save.RegisterSaveMetaContributor(static saveContext => BuildSaveMetadata(saveContext));
    }

    private static Dictionary<string, string> BuildSaveMetadata(SaveMetaBuildContext context)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        var board = context.SceneAccess.FindByName(Match3Keys.BoardEntityName);
        if (board is null)
            return metadata;

        metadata["match3.score"] = ReadInt(board, Match3Keys.BoardScore).ToString(CultureInfo.InvariantCulture);
        metadata["match3.moves"] = ReadInt(board, Match3Keys.BoardMoves).ToString(CultureInfo.InvariantCulture);
        metadata["match3.bestCombo"] = ReadInt(board, Match3Keys.BoardBestCombo).ToString(CultureInfo.InvariantCulture);
        metadata["match3.phase"] = board.TryGetData<string>(Match3Keys.BoardPhase, out var phase) ? phase : Match3Keys.PhaseReady;
        metadata["match3.seed"] = board.TryGetData<string>(Match3Keys.BoardSeed, out var seed) ? seed : Match3Keys.DefaultSeed;
        metadata["match3.saved"] = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        return metadata;
    }

    private static int ReadInt(Origo.Core.Abstractions.Entity.IReadOnlySndEntity entity, string key) =>
        entity.TryGetData<int>(key, out var value) ? value : 0;
}
