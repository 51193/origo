using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Save.Meta;
using Origo.Core.Snd;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;
using Origo.EvolutionDemo.Logic.V4;

namespace Origo.EvolutionDemo;

public partial class DemoUi
{
    private void BuildUi()
    {
        _root = new Control
        {
            Name = "UiRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_root);
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.SetOffsetsPreset(Control.LayoutPreset.FullRect);

        _shade = new ColorRect
        {
            Color = ShadeColor,
            MouseFilter = Control.MouseFilterEnum.Stop,
            Visible = false,
        };
        _root.AddChild(_shade);
        _shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _shade.SetOffsetsPreset(Control.LayoutPreset.FullRect);

        BuildHud();
        BuildInspector();
        BuildDiversityPanel();
        BuildAdvancedPanel();
        BuildFastForwardPanel();
        BuildMenu();
        BuildNewGame();
        BuildLoadPanel();
        BuildSavePanel();
        BuildPausePanel();
        BuildExtinctPanel();
        BuildBoxPanel();

        _toastLabel = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Center,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _toastLabel.AddThemeFontSizeOverride("font_size", 18);
        _toastLabel.AddThemeConstantOverride("outline_size", 5);
        _toastLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
        _root.AddChild(_toastLabel);
        _toastLabel.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        _toastLabel.OffsetLeft = 0f;
        _toastLabel.OffsetRight = 0f;
        _toastLabel.OffsetTop = -92f;
        _toastLabel.OffsetBottom = -56f;

        _loadingLabel = new Label
        {
            Text = "Preparing the pond...",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _loadingLabel.AddThemeFontSizeOverride("font_size", 22);
        _loadingLabel.AddThemeColorOverride("font_color", AccentColor);
        _loadingLabel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _loadingLabel.SetOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_loadingLabel);

        _confirmDialog = new ConfirmationDialog { Title = "Confirm", Size = new Vector2I(420, 180) };
        AddChild(_confirmDialog);

        _menuPanel.Visible = false;
        _newGamePanel.Visible = false;
        _loadPanel.Visible = false;
        _savePanel.Visible = false;
        _pausePanel.Visible = false;
        _extinctPanel.Visible = false;
        _boxPanel.Visible = false;
        _diversityPanel.Visible = false;
        _advancedPanel.Visible = false;
        _fastForwardPanel.Visible = false;
        _fastForwardOverlay.Visible = false;
        _hud.Visible = false;
        _toastLabel.Visible = false;
        _hintLabel.Visible = false;
        _inspector.Visible = false;
        _shade.Visible = false;
    }

    private void BuildHud()
    {
        _hud = new PanelContainer();
        _hud.AddThemeStyleboxOverride("panel", PanelStyle(PanelColor, 0));
        _root.AddChild(_hud);
        _hud.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _hud.OffsetLeft = 0f;
        _hud.OffsetRight = 0f;
        _hud.OffsetTop = 0f;
        _hud.OffsetBottom = 64f;

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        _hud.AddChild(margin);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        margin.AddChild(row);

        _hudLabel = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _hudLabel.AddThemeFontSizeOverride("font_size", 15);
        row.AddChild(_hudLabel);

        var boxes = MakeButton("Eco Boxes", 112);
        boxes.Pressed += OpenBoxes;
        boxes.TooltipText = "Manage ecology boxes (G)";
        boxes.AddThemeColorOverride("font_color", AccentColor);
        row.AddChild(boxes);

        _pauseButton = MakeButton("Pause", 76);
        _pauseButton.Pressed += ToggleHudPause;
        row.AddChild(_pauseButton);
        foreach (var speed in new[] { 1, 2, 4, 8 })
        {
            var value = speed;
            var button = MakeButton($"{speed}x", 44);
            button.Pressed += () => SetSpeed(value);
            row.AddChild(button);
        }

        _feedButton = MakeButton("Feed", 100);
        _feedButton.Pressed += Feed;
        row.AddChild(_feedButton);
        _toolButton = MakeButton("Tool: Inspect", 112);
        _toolButton.Pressed += CyclePondTool;
        row.AddChild(_toolButton);
        _viewModeButton = MakeButton("View: Normal", 112);
        _viewModeButton.Pressed += CycleViewMode;
        row.AddChild(_viewModeButton);
        var starButton = MakeButton("Star", 58);
        starButton.Pressed += JumpToStarCreature;
        row.AddChild(starButton);
        var diversity = MakeButton("Diversity", 100);
        diversity.Pressed += OpenDiversity;
        row.AddChild(diversity);
        var iterate = MakeButton("Iterate", 84);
        iterate.Pressed += OpenFastForward;
        row.AddChild(iterate);
        var save = MakeButton("Save", 68);
        save.Pressed += OpenSave;
        row.AddChild(save);
        var menu = MakeButton("Menu", 68);
        menu.Pressed += OpenPause;
        row.AddChild(menu);

        _hintLabel = new Label
        {
            Text = "Wheel zoom · right-drag pan · 1-6 tools · F follow · V filter · Tab star · Eco Boxes (G) · U unlocks · ~ console.",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _hintLabel.AddThemeFontSizeOverride("font_size", 13);
        _hintLabel.AddThemeColorOverride("font_color", MutedColor);
        _hintLabel.AddThemeConstantOverride("outline_size", 4);
        _hintLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.8f));
        _root.AddChild(_hintLabel);
        _hintLabel.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        _hintLabel.OffsetLeft = 0f;
        _hintLabel.OffsetRight = 0f;
        _hintLabel.OffsetTop = -38f;
        _hintLabel.OffsetBottom = -12f;
    }

    private void BuildInspector()
    {
        _inspector = new PanelContainer();
        _inspector.AddThemeStyleboxOverride("panel", PanelStyle(new Color(0.035f, 0.08f, 0.11f, 0.97f), 10));
        _root.AddChild(_inspector);
        _inspector.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _inspector.OffsetLeft = -470f;
        _inspector.OffsetTop = -490f;
        _inspector.OffsetRight = -20f;
        _inspector.OffsetBottom = -58f;

        var margin = new MarginContainer();
        foreach (var side in new[] { "margin_left", "margin_right" })
            margin.AddThemeConstantOverride(side, 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        _inspector.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        margin.AddChild(column);

        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 8);
        _inspectorTitle = new Label
        {
            Text = "Creature",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _inspectorTitle.AddThemeFontSizeOverride("font_size", 20);
        titleRow.AddChild(_inspectorTitle);
        _followButton = MakeButton("Follow (F)", 96);
        _followButton.Pressed += ToggleFollowSelected;
        titleRow.AddChild(_followButton);
        column.AddChild(titleRow);
        var lookRow = new HBoxContainer();
        lookRow.AddThemeConstantOverride("separation", 10);
        _inspectorSwatch = new ColorRect
        {
            CustomMinimumSize = new Vector2(26f, 26f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        lookRow.AddChild(_inspectorSwatch);
        _inspectorLook = new Label { Modulate = MutedColor };
        _inspectorLook.AddThemeFontSizeOverride("font_size", 13);
        lookRow.AddChild(_inspectorLook);
        column.AddChild(lookRow);
        _inspectorBrain = new NeuralGraphView
        {
            CustomMinimumSize = new Vector2(420f, 110f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        column.AddChild(_inspectorBrain);
        _inspectorStats = new Label();
        _inspectorStats.AddThemeFontSizeOverride("font_size", 13);
        column.AddChild(_inspectorStats);
        _inspectorGenome = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.Word,
            CustomMinimumSize = new Vector2(420f, 78f),
        };
        _inspectorGenome.AddThemeFontSizeOverride("font_size", 13);
        column.AddChild(_inspectorGenome);
        _inspectorSensors = new Label { Modulate = MutedColor };
        _inspectorSensors.AddThemeFontSizeOverride("font_size", 12);
        column.AddChild(_inspectorSensors);
    }

    private void BuildBoxPanel()
    {
        _boxPanel = CenterPanel(820f, 620f);
        var column = VBox(_boxPanel);
        column.AddChild(Title("ECOLOGY BOXES", 28));
        _boxPanelStatus = LabelText(string.Empty, MutedColor);
        column.AddChild(_boxPanelStatus);
        _boxList = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _boxList.AddThemeConstantOverride("separation", 6);
        column.AddChild(_boxList);
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        var sandbox = MakeButton("Create sandbox", 150);
        sandbox.Pressed += () => CreateBox(restricted: false);
        actions.AddChild(sandbox);
        var forage = MakeButton("Create no-predation", 180);
        forage.Pressed += () => CreateBox(restricted: true);
        actions.AddChild(forage);
        var empty = MakeButton("Create empty", 130);
        empty.Pressed += () => CreateBox(restricted: false, manual: true);
        actions.AddChild(empty);
        var pauseAll = MakeButton("Pause all", 95);
        pauseAll.Pressed += () => SetAllBoxesPaused(true);
        actions.AddChild(pauseAll);
        var resumeAll = MakeButton("Resume all", 100);
        resumeAll.Pressed += () => SetAllBoxesPaused(false);
        actions.AddChild(resumeAll);
        var close = MakeButton("Close", 90);
        close.Pressed += CloseBoxes;
        actions.AddChild(close);
        column.AddChild(actions);
    }

    private void BuildDiversityPanel()
    {
        _diversityPanel = CenterPanel(820f, 620f);
        var column = VBox(_diversityPanel);
        column.AddChild(Title("DIVERSITY BOARD", 28));
        _diversityIndex = new Label();
        _diversityIndex.AddThemeFontSizeOverride("font_size", 30);
        _diversityIndex.AddThemeColorOverride("font_color", AccentColor);
        column.AddChild(_diversityIndex);
        _diversityStats = new Label { Modulate = MutedColor };
        _diversityStats.AddThemeFontSizeOverride("font_size", 13);
        column.AddChild(_diversityStats);
        column.AddChild(LabelText("Diversity over the last samples", MutedColor));
        _diversityChart = new DiversitySparkline
        {
            CustomMinimumSize = new Vector2(0f, 130f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        column.AddChild(_diversityChart);
        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 24);
        var themeColumn = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        themeColumn.AddChild(LabelText("COLOR THEMES", MutedColor));
        _diversityThemeRows = new VBoxContainer();
        _diversityThemeRows.AddThemeConstantOverride("separation", 3);
        themeColumn.AddChild(_diversityThemeRows);
        split.AddChild(themeColumn);
        var lineageColumn = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        lineageColumn.AddChild(LabelText("LINEAGES", MutedColor));
        _diversityLineageRows = new VBoxContainer();
        _diversityLineageRows.AddThemeConstantOverride("separation", 3);
        lineageColumn.AddChild(_diversityLineageRows);
        split.AddChild(lineageColumn);
        column.AddChild(split);
        _diversityPatterns = new Label { Modulate = MutedColor };
        _diversityPatterns.AddThemeFontSizeOverride("font_size", 12);
        column.AddChild(_diversityPatterns);
        var close = WideButton("Close");
        close.Pressed += CloseModals;
        column.AddChild(close);
    }

    private void OpenDiversity()
    {
        if (_busy || !_gameVisible)
            return;
        HideAllPanels();
        _diversityPanel.Visible = true;
        _shade.Visible = true;
        _toastLabel.Visible = false;
        _diversityTimer = 0d;
        RefreshDiversity();
    }

    private void UpdateDiversity(double delta)
    {
        if (!_gameVisible)
            return;

        if (!_diversityPanel.Visible)
        {
            var controller = FindController();
            if (controller is null || ReadBool(controller, DemoKeys.Paused, false))
                return;
            _diversityTimer -= delta;
            if (_diversityTimer > 0d)
                return;
            _diversityTimer = 2d;
            SampleDiversitySparkline();
            return;
        }

        _diversityTimer -= delta;
        if (_diversityTimer > 0d)
            return;
        _diversityTimer = 0.5d;
        RefreshDiversity();
    }

    private void SampleDiversitySparkline()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        if (session is null)
            return;

        var genomes = new List<string>();
        foreach (var entity in session.GetEntities())
        {
            var (found, kind) = entity.TryGetData<string>(DemoKeys.Kind);
            if (!found || !string.Equals(kind, DemoKeys.CreatureKind, StringComparison.Ordinal))
                continue;
            var genome = ReadString(entity, DemoKeys.BodyGenome, string.Empty);
            if (genome.Length == 0)
                continue;
            genomes.Add(GenomeAppearance.CanonicalHex(genome));
        }

        if (genomes.Count == 0)
            return;
        var metrics = GenomeDiversity.Analyze(genomes);
        var index = Math.Clamp(
            (metrics.MeanPairwiseDistance * 0.65f) + (metrics.MeanAlleleEntropy * 0.35f),
            0f, 1f);
        _diversityChart.Push(index);
    }

    private void RefreshDiversity()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        if (session is null)
            return;

        var genomes = new List<string>();
        var bodySet = new HashSet<string>(StringComparer.Ordinal);
        var themes = new int[CreatureAppearance.ThemeCount];
        var themeColors = new Color[CreatureAppearance.ThemeCount];
        var patterns = new int[CreatureAppearance.PatternCount];
        var lineages = new Dictionary<int, int>();
        foreach (var entity in session.GetEntities())
        {
            var (found, kind) = entity.TryGetData<string>(DemoKeys.Kind);
            if (!found || !string.Equals(kind, DemoKeys.CreatureKind, StringComparison.Ordinal))
                continue;
            var genome = ReadString(entity, DemoKeys.BodyGenome, string.Empty);
            if (genome.Length == 0)
                continue;
            var canonical = GenomeAppearance.CanonicalHex(genome);
            genomes.Add(canonical);
            bodySet.Add(canonical);
            var look = GenomeAppearance.Derive(canonical);
            if (themes[look.ThemeIndex] == 0)
                themeColors[look.ThemeIndex] = ToColor(look.Body);
            themes[look.ThemeIndex]++;
            patterns[(int)look.Pattern]++;
            var lineage = ReadInt(entity, DemoKeys.Lineage, 1);
            lineages[lineage] = lineages.GetValueOrDefault(lineage) + 1;
        }

        var metrics = GenomeDiversity.Analyze(genomes);
        var index = Math.Clamp(
            (metrics.MeanPairwiseDistance * 0.65f) + (metrics.MeanAlleleEntropy * 0.35f),
            0f, 1f);
        _diversityStats.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"Population {metrics.Population}   Genomes {bodySet.Count}   Lineages {lineages.Count}\n" +
            $"Mean Hamming {metrics.MeanPairwiseDistance:0.000}   Allele entropy {metrics.MeanAlleleEntropy:0.000}");
        _diversityIndex.Text = string.Create(CultureInfo.InvariantCulture, $"Diversity index  {index:0.00}");
        _diversityChart.Push(index);

        var themeRows = new List<(string Name, int Count, Color Color)>(CreatureAppearance.ThemeCount);
        for (var i = 0; i < themes.Length; i++)
            if (themes[i] > 0)
                themeRows.Add((GenomeAppearance.ThemeNameFor(i), themes[i], themeColors[i]));
        FillDistribution(_diversityThemeRows, themeRows);

        var lineageRows = lineages
            .OrderByDescending(pair => pair.Value)
            .Take(8)
            .Select(pair => (
                Name: $"lineage {pair.Key}",
                Count: pair.Value,
                Color: Color.FromHsv(Mathf.PosMod(pair.Key * 0.618034f, 1f), 0.62f, 0.98f)))
            .ToList();
        FillDistribution(_diversityLineageRows, lineageRows);

        var patternSummary = string.Join(" · ", patterns
            .Select((count, i) => (count, i))
            .Where(item => item.count > 0)
            .OrderByDescending(item => item.count)
            .Take(6)
            .Select(item => $"{(CreaturePattern)item.i} {item.count}"));
        _diversityPatterns.Text = $"Patterns: {patternSummary}";
    }

    private static void FillDistribution(
        VBoxContainer host,
        List<(string Name, int Count, Color Color)> rows)
    {
        foreach (var child in host.GetChildren())
        {
            host.RemoveChild(child);
            child.QueueFree();
        }

        if (rows.Count == 0)
        {
            host.AddChild(LabelText("—", MutedColor));
            return;
        }

        var max = Math.Max(1, rows[0].Count);
        foreach (var row in rows)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 6);
            line.AddChild(new ColorRect
            {
                Color = row.Color,
                CustomMinimumSize = new Vector2(10f, 10f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            var label = new Label
            {
                Text = row.Name,
                CustomMinimumSize = new Vector2(120f, 0f),
            };
            label.AddThemeFontSizeOverride("font_size", 12);
            line.AddChild(label);
            var bar = new ProgressBar
            {
                MaxValue = max,
                Value = row.Count,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(120f, 12f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            bar.AddThemeStyleboxOverride("background", PanelStyle(new Color(0.08f, 0.14f, 0.18f, 0.8f), 4));
            bar.AddThemeStyleboxOverride("fill", PanelStyle(row.Color, 4));
            line.AddChild(bar);
            var value = new Label { Text = row.Count.ToString(CultureInfo.InvariantCulture) };
            value.AddThemeFontSizeOverride("font_size", 12);
            line.AddChild(value);
            host.AddChild(line);
        }
    }

    private void CyclePondTool() => SetPondTool((PondTool)(((int)_activeTool + 1) % 6));

    private void SetPondTool(PondTool tool)
    {
        _activeTool = tool;
        var label = tool switch
        {
            PondTool.DropSoft => "Soft Food",
            PondTool.DropTough => "Tough Food",
            PondTool.DropToxic => "Toxic Food",
            PondTool.Mutate => "Mutate",
            PondTool.Cull => "Cull",
            _ => "Inspect",
        };
        if (_toolButton is not null)
            _toolButton.Text = $"Tool: {label}";
        ShowToast($"Active tool: {label}");
    }

    private void ApplyPondTool(Vector2 worldPoint)
    {
        var pickRadius = (int)MathF.Ceiling(MathF.Max(20f, 30f / _entry.WorldView.ViewScale));
        switch (_activeTool)
        {
            case PondTool.DropSoft:
                if (InvokeWorldControl(new WorldControlCommand(
                        WorldControlStrategy.ActionDropFoodAt,
                        IntValue: (int)FoodType.Soft,
                        FloatValue: worldPoint.X,
                        FloatValue2: worldPoint.Y,
                        StringValue: "12")))
                    ShowToast("Dropped soft nutrients at cursor.");
                break;

            case PondTool.DropTough:
                if (InvokeWorldControl(new WorldControlCommand(
                        WorldControlStrategy.ActionDropFoodAt,
                        IntValue: (int)FoodType.Tough,
                        FloatValue: worldPoint.X,
                        FloatValue2: worldPoint.Y,
                        StringValue: "12")))
                    ShowToast("Dropped tough nutrients at cursor.");
                break;

            case PondTool.DropToxic:
                if (InvokeWorldControl(new WorldControlCommand(
                        WorldControlStrategy.ActionDropFoodAt,
                        IntValue: (int)FoodType.Toxic,
                        FloatValue: worldPoint.X,
                        FloatValue2: worldPoint.Y,
                        StringValue: "12")))
                    ShowToast("Dropped toxic nutrients at cursor.");
                break;

            case PondTool.Mutate:
                if (InvokeWorldControl(new WorldControlCommand(
                        WorldControlStrategy.ActionMutateAt,
                        IntValue: pickRadius,
                        FloatValue: worldPoint.X,
                        FloatValue2: worldPoint.Y)))
                    ShowToast("Induced mutated offspring at cursor.");
                break;

            case PondTool.Cull:
                if (InvokeWorldControl(new WorldControlCommand(
                        WorldControlStrategy.ActionCullAt,
                        IntValue: pickRadius,
                        FloatValue: worldPoint.X,
                        FloatValue2: worldPoint.Y)))
                    ShowToast("Culled creature at cursor.");
                break;
        }
    }

    private void ToggleFollowSelected()
    {
        if (_selectedName is null)
        {
            _entry.WorldView.FollowSelected = false;
            UpdateFollowButton();
            return;
        }

        _entry.WorldView.FollowSelected = !_entry.WorldView.FollowSelected;
        UpdateFollowButton();
        ShowToast(_entry.WorldView.FollowSelected
            ? $"Following {_selectedName}"
            : "Camera unpinned.");
    }

    private void UpdateFollowButton()
    {
        if (_followButton is null)
            return;
        _followButton.Text = _entry.WorldView.FollowSelected ? "Following" : "Follow (F)";
    }

    private void CycleViewMode()
    {
        var next = (EvolutionViewMode)(((int)_entry.WorldView.ViewMode + 1) % 4);
        _entry.WorldView.ViewMode = next;
        _entry.WorldView.QueueRedraw();
        if (_viewModeButton is not null)
            _viewModeButton.Text = $"View: {next}";
        ShowToast($"View filter: {next}");
    }

    private void JumpToStarCreature()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        if (session is null)
            return;

        ISndEntity? topKiller = null;
        var bestKills = -1;
        ISndEntity? oldest = null;
        var bestAge = -1f;
        var lineageCounts = new Dictionary<int, int>();
        var lineageSample = new Dictionary<int, ISndEntity>();
        foreach (var entity in session.GetEntities())
        {
            if (entity.IsPendingKill)
                continue;
            var (found, kind) = entity.TryGetData<string>(DemoKeys.Kind);
            if (!found || !string.Equals(kind, DemoKeys.CreatureKind, StringComparison.Ordinal))
                continue;

            var kills = ReadInt(entity, DemoKeys.Kills, 0);
            if (kills > bestKills)
            {
                bestKills = kills;
                topKiller = entity;
            }

            var age = ReadFloat(entity, DemoKeys.Age, 0f);
            if (age > bestAge)
            {
                bestAge = age;
                oldest = entity;
            }

            var lineage = ReadInt(entity, DemoKeys.Lineage, 1);
            lineageCounts[lineage] = lineageCounts.GetValueOrDefault(lineage) + 1;
            lineageSample.TryAdd(lineage, entity);
        }

        ISndEntity? dominant = null;
        var bestLineageCount = -1;
        foreach (var pair in lineageCounts)
        {
            if (pair.Value > bestLineageCount)
            {
                bestLineageCount = pair.Value;
                dominant = lineageSample[pair.Key];
            }
        }

        var mode = _starCycleIndex++ % 3;
        var (label, target) = mode switch
        {
            0 when topKiller is not null && bestKills > 0 => ($"Top predator ({bestKills} kills)", topKiller),
            1 when oldest is not null => ($"Oldest veteran ({bestAge:0}s)", oldest),
            _ when dominant is not null => ($"Dominant lineage ({bestLineageCount})", dominant),
            _ => (oldest is not null ? $"Oldest ({bestAge:0}s)" : "None", oldest),
        };
        if (target is null)
            return;

        _selectedName = target.Name;
        _entry.WorldView.SelectedName = _selectedName;
        _entry.WorldView.FollowSelected = true;
        InvokeWorldControl(new WorldControlCommand(
            WorldControlStrategy.ActionSetInspectTarget,
            StringValue: _selectedName));
        var pos = new Vector2(ReadFloat(target, DemoKeys.X, 0f), ReadFloat(target, DemoKeys.Y, 0f));
        _entry.WorldView.FocusOn(pos);
        _inspector.Visible = true;
        UpdateFollowButton();
        UpdateInspector();
        ShowToast($"Spotlight: {label} · {target.Name}");
    }

    private static float[] ParseSensorFloats(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw == "—")
            return [];
        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var values = new float[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                values[i] = parsed;
        }

        return values;
    }

    private static Color ToColor(AppearanceColor color) => new(color.R, color.G, color.B);

}
