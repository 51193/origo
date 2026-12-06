using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>
///     Optional automated acceptance runner for local/CI smoke checks:
///     ORIGO_DEMO_SMOKE=1 starts a deterministic pond, lets it run, saves,
///     reloads, and verifies that the population and simulation time survive.
///     It is not part of the normal player flow.
/// </summary>
public partial class DemoSmokeRunner : Node
{
    private const int StartupFrameLimit = 600;
    private const int RunningFrameLimit = 6000;
    private const float MinimumSmokeGenerationSeconds = 30f;
    private const string SmokeSlot = "smoke_slot";

    private readonly DemoEntry _entry;
    private readonly float _targetSeconds;
    private readonly int _smokeSeed;
    private readonly float _fastForwardTarget;
    private readonly string _benchmarkSaveSlot;
    private readonly float _checkpointInterval;
    private int _state;
    private int _frame;
    private int _savedPopulation;
    private string? _migrationMigrantName;
    private string? _migrationGenome;
    private string? _migrationSourceBox;
    private bool _checkpointsVerified;
    private int _switchSmokePhase;
    private int _switchSmokeWait;
    private bool _switchPanelOpened;
    private float _pauseMeadowTime;
    private float _pausePondTime;
    private int _pauseWait;
    private int _migrationRootLineage;
    private float _savedTime;
    private int _restoredCreatures;
    private int _restoredGeneration;
    private float _restoredTime;
    private int _restoredFood;
    private float _fastForwardStartTime;
    private int _resetPopulation;
    private bool _spedUp;
    private readonly string? _screenshotDir = OS.GetEnvironment("ORIGO_DEMO_SCREENSHOT_DIR");
    private bool _menuShotTaken;
    private bool _gameShotTaken;
    private bool _startInputClicked;
    private bool _diversityShotTaken;
    private bool _cameraTested;
    private readonly CampaignPurchaseStrategy? _campaignStrategy;
    private readonly GameplayMode _smokeMode;
    private readonly bool _campaignFresh;
    private readonly bool _allowEnrichment;
    private readonly bool _allowPredation;
    private readonly float _purchaseInterval;
    private readonly string? _purchaseLogPath;
    private int _campaignPurchases;
    private float _firstPurchaseTime = -1f;
    private float _lastPurchaseTime = -1f;
    private float _nextPurchaseTime = -1f;
    private bool _purchaseLogStarted;
    private string? _campaignConfigurationError;
    private int _verifiedCheckpoints;
    private float _continueTargetTime;
    private float _fastForwardedTime;
    private int _expectedCheckpoints;
    private string? _configurationError;
    private readonly DateTime _runStartedUtc = DateTime.UtcNow;

    public DemoSmokeRunner(DemoEntry entry)
    {
        _entry = entry;
        _targetSeconds = float.TryParse(
            OS.GetEnvironment("ORIGO_DEMO_SMOKE_SECONDS"),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var seconds)
            ? Math.Max(2f, seconds)
            : 2f;
        _smokeSeed = int.TryParse(
            OS.GetEnvironment("ORIGO_DEMO_SMOKE_SEED"),
            System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,
            out var seed)
            ? seed
            : 20261101;
        _fastForwardTarget = float.TryParse(
            OS.GetEnvironment("ORIGO_DEMO_SMOKE_FAST_FORWARD"),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var fastForward)
            ? Math.Max(1f, fastForward)
            : 3f;
        _benchmarkSaveSlot = OS.GetEnvironment("ORIGO_DEMO_SMOKE_SAVE_SLOT");
        _checkpointInterval = float.TryParse(
            OS.GetEnvironment("ORIGO_DEMO_SMOKE_CHECKPOINT_INTERVAL"),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var checkpointInterval)
            ? checkpointInterval
            : 0f;
        if (_checkpointInterval < 0f
            || (_checkpointInterval > 0f
                && _checkpointInterval < IterateCheckpointSchedule.MinimumIntervalSeconds))
        {
            _configurationError =
                "ORIGO_DEMO_SMOKE_CHECKPOINT_INTERVAL must be 0 or at least " +
                $"{IterateCheckpointSchedule.MinimumIntervalSeconds:0} simulation seconds.";
        }

        var strategyText = OS.GetEnvironment("ORIGO_DEMO_CAMPAIGN_STRATEGY").Trim();
        var autoplayText = OS.GetEnvironment("ORIGO_DEMO_CAMPAIGN_AUTOPLAY").Trim();
        if (strategyText.Length > 0)
        {
            if (!TryParseStrategy(strategyText, out var parsed))
            {
                _campaignConfigurationError =
                    $"Unknown ORIGO_DEMO_CAMPAIGN_STRATEGY '{strategyText}'; expected greedy, planned, cheapest, or idle.";
            }
            else
            {
                _campaignStrategy = parsed;
            }
        }
        else if (autoplayText is "greedy" or "planned" or "cheapest" or "idle")
        {
            _campaignStrategy = ParseStrategy(autoplayText);
        }
        else if (string.Equals(autoplayText, "1", StringComparison.Ordinal))
        {
            _campaignStrategy = CampaignPurchaseStrategy.Planned;
        }

        _smokeMode = _campaignStrategy is null ? GameplayMode.Sandbox : GameplayMode.Campaign;
        _campaignFresh = ParseBoolean(
            OS.GetEnvironment("ORIGO_DEMO_CAMPAIGN_FRESH"), defaultValue: true,
            "ORIGO_DEMO_CAMPAIGN_FRESH", ref _configurationError);
        _allowEnrichment = ParseBoolean(
            OS.GetEnvironment("ORIGO_DEMO_CAMPAIGN_ENRICHMENT"), defaultValue: true,
            "ORIGO_DEMO_CAMPAIGN_ENRICHMENT", ref _configurationError);
        _allowPredation = ParseBoolean(
            OS.GetEnvironment("ORIGO_DEMO_CAMPAIGN_PREDATION"), defaultValue: true,
            "ORIGO_DEMO_CAMPAIGN_PREDATION", ref _configurationError);
        var defaultInterval = _campaignStrategy switch
        {
            CampaignPurchaseStrategy.Greedy => 0f,
            CampaignPurchaseStrategy.Planned => 10f,
            CampaignPurchaseStrategy.Cheapest => 15f,
            CampaignPurchaseStrategy.Idle => 300f,
            _ => 0f,
        };
        _purchaseInterval = float.TryParse(
            OS.GetEnvironment("ORIGO_DEMO_CAMPAIGN_PURCHASE_INTERVAL"),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var purchaseInterval)
            ? purchaseInterval
            : defaultInterval;
        if (_campaignStrategy is not null
            && (!float.IsFinite(_purchaseInterval)
                || _purchaseInterval < 0f
                || (_campaignStrategy != CampaignPurchaseStrategy.Greedy && _purchaseInterval <= 0f)))
        {
            _campaignConfigurationError =
                "ORIGO_DEMO_CAMPAIGN_PURCHASE_INTERVAL must be positive for planned/cheapest/idle and non-negative for greedy.";
        }

        _purchaseLogPath = OS.GetEnvironment("ORIGO_DEMO_CAMPAIGN_PURCHASE_LOG").Trim() is { Length: > 0 } path
            ? path
            : null;
    }

    private static bool TryParseStrategy(string text, out CampaignPurchaseStrategy strategy)
    {
        switch (text)
        {
            case "greedy":
                strategy = CampaignPurchaseStrategy.Greedy;
                return true;
            case "planned":
                strategy = CampaignPurchaseStrategy.Planned;
                return true;
            case "cheapest":
                strategy = CampaignPurchaseStrategy.Cheapest;
                return true;
            case "idle":
                strategy = CampaignPurchaseStrategy.Idle;
                return true;
            default:
                strategy = default;
                return false;
        }
    }

    private static CampaignPurchaseStrategy ParseStrategy(string text) =>
        text switch
        {
            "greedy" => CampaignPurchaseStrategy.Greedy,
            "planned" => CampaignPurchaseStrategy.Planned,
            "cheapest" => CampaignPurchaseStrategy.Cheapest,
            "idle" => CampaignPurchaseStrategy.Idle,
            _ => throw new InvalidOperationException($"Unknown campaign strategy '{text}'."),
        };

    private static bool ParseBoolean(
        string text, bool defaultValue, string option, ref string? error)
    {
        if (text.Length == 0)
            return defaultValue;
        if (string.Equals(text, "1", StringComparison.Ordinal))
            return true;
        if (string.Equals(text, "0", StringComparison.Ordinal))
            return false;
        error ??= $"{option} must be 0 or 1.";
        return defaultValue;
    }

    public override void _Process(double delta)
    {
        try
        {
            if (_configurationError is not null)
                throw new InvalidOperationException(_configurationError);
            if (_campaignConfigurationError is not null)
                throw new InvalidOperationException(_campaignConfigurationError);
            Tick();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"DEMO_SMOKE_FAILED {ex.GetType().Name}: {ex.Message}");
            GetTree().Quit(4);
        }
    }

    private bool HasFoodOutsidePond()
    {
        var session = _entry.Runtime.SessionManager.ForegroundSession;
        if (session is null)
            return false;
        foreach (var entity in session.GetEntities())
        {
            var (isFood, kind) = entity.TryGetData<string>(DemoKeys.Kind);
            if (!isFood || !string.Equals(kind, DemoKeys.FoodKind, StringComparison.Ordinal))
                continue;

            var (hasX, x) = entity.TryGetData<float>(DemoKeys.X);
            var (hasY, y) = entity.TryGetData<float>(DemoKeys.Y);
            if (!hasX || !hasY)
                continue;
            if ((x * x) + (y * y) > Tuning.PondRadius * Tuning.PondRadius)
                return true;
        }

        return false;
    }

    private static void AssertWithinCaps((int creatures, int food, int generation, float time, string phase) stats)
    {
        if (stats.creatures > Tuning.PopulationCap)
            throw new InvalidOperationException(
                $"Population {stats.creatures} exceeds the cap {Tuning.PopulationCap}.");
        if (stats.food > Tuning.FoodCap)
            throw new InvalidOperationException(
                $"Food {stats.food} exceeds the cap {Tuning.FoodCap}.");
    }

    private float ReadContinueTargetTime()
    {
        var entries = _entry.Context.Persistence.Save.ListSavesWithMetaData();
        var candidates = entries
            .Select(entry => new ContinueTargetCandidate(
                entry.SaveId,
                entry.MetaData.TryGetValue(DemoEntry.SavedUtcKey, out var savedUtc) ? savedUtc : null))
            .ToList();
        var target = ContinueTargetPolicy.Pick(
            candidates, DemoEntry.AutoSaveId, DemoEntry.IterateCheckpointSlotPrefix)
            ?? throw new InvalidOperationException("No continue target save exists.");
        var entry = entries.First(candidate => string.Equals(candidate.SaveId, target, StringComparison.Ordinal));
        if (!entry.MetaData.TryGetValue("demo.time", out var timeText))
            throw new InvalidOperationException(
                $"Continue target '{target}' has no demo.time metadata.");
        if (!float.TryParse(timeText, CultureInfo.InvariantCulture, out var time))
            throw new InvalidOperationException(
                $"Continue target '{target}' has an unparseable demo.time metadata value.");
        return time;
    }
    private void AssertCameraFit()
    {
        var viewport = GetViewport().GetVisibleRect().Size;
        if (viewport.X <= 180f || viewport.Y <= 160f)
            return;
        var expected = MathF.Max(
            0.02f,
            MathF.Min(
                (viewport.X - 180f) / (Tuning.PondRadius * 2f),
                (viewport.Y - 160f) / (Tuning.PondRadius * 2f)));
        if (MathF.Abs(_entry.WorldView.FitViewScale - expected) > 0.001f)
            throw new InvalidOperationException(
                $"Camera fit {_entry.WorldView.FitViewScale:0.0000} is stale for pond radius {Tuning.PondRadius:0}; expected {expected:0.0000}.");
    }

    private Vector2 ToWindowPosition(Vector2 viewportPosition)
    {
        var viewportSize = GetViewport().GetVisibleRect().Size;
        var windowSize = DisplayServer.WindowGetSize();
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return viewportPosition;
        return new Vector2(
            viewportPosition.X * windowSize.X / viewportSize.X,
            viewportPosition.Y * windowSize.Y / viewportSize.Y);
    }

    private void Capture(string fileName)
    {
        if (string.IsNullOrWhiteSpace(_screenshotDir))
            return;
        try
        {
            System.IO.Directory.CreateDirectory(_screenshotDir);
            var image = GetViewport().GetTexture().GetImage();
            image.SavePng(System.IO.Path.Combine(_screenshotDir, fileName));
            GD.Print($"DEMO_SCREENSHOT {fileName}");
        }
        catch (Exception ex)
        {
            GD.PushWarning($"DEMO_SCREENSHOT failed: {ex.Message}");
        }
    }

    private void Tick()
    {
        var ui = _entry.Ui;
        if (ui is null)
            return;

        if (_campaignStrategy is not null
            && _state == 6
            && _entry.Ui.IsFastForwardingForSmoke
            && _entry.Session.Runtime.Progression.Mode == GameplayMode.Campaign)
            TryCampaignPurchases();

        switch (_state)
        {
            case 0:
                if (!ui.IsReadyForSmoke)
                    return;
                if (!_menuShotTaken)
                {
                    _frame++;
                    if (_frame < 3)
                        return;
                    _menuShotTaken = true;
                    Capture("menu.png");
                    if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.Ordinal))
                    {
                        ui.StartSmokeGame(_smokeSeed, _smokeMode);
                        _state = 1;
                        _frame = 0;
                        break;
                    }

                    if (!ui.TryGetMenuButtonCenter("New Game", out var buttonCenter))
                        throw new InvalidOperationException("The main menu New Game button was not found.");
                    buttonCenter = ToWindowPosition(buttonCenter);
                    Input.ParseInputEvent(new InputEventMouseMotion
                    {
                        Position = buttonCenter,
                        GlobalPosition = buttonCenter,
                    });
                    Input.ParseInputEvent(new InputEventMouseButton
                    {
                        Position = buttonCenter,
                        GlobalPosition = buttonCenter,
                        ButtonIndex = MouseButton.Left,
                        Pressed = true,
                    });
                    Input.ParseInputEvent(new InputEventMouseButton
                    {
                        Position = buttonCenter,
                        GlobalPosition = buttonCenter,
                        ButtonIndex = MouseButton.Left,
                        Pressed = false,
                    });
                    _frame = 0;
                    _state = 10;
                    break;
                }
                ui.StartSmokeGame(_smokeSeed, _smokeMode);
                _state = 1;
                _frame = 0;
                break;

            case 10:
                _frame++;
                if (_frame > 30)
                    throw new InvalidOperationException("Clicking the main menu New Game button did not open the panel.");
                if (!ui.IsNewGamePanelVisibleForSmoke)
                    break;
                GD.Print("DEMO_MENU_INPUT_OK");
                if (!ui.TryGetVisibleButtonCenter("Start", out var startCenter))
                    throw new InvalidOperationException("The New Game Start button was not found.");
                startCenter = ToWindowPosition(startCenter);
                Input.ParseInputEvent(new InputEventMouseMotion
                {
                    Position = startCenter,
                    GlobalPosition = startCenter,
                });
                Input.ParseInputEvent(new InputEventMouseButton
                {
                    Position = startCenter,
                    GlobalPosition = startCenter,
                    ButtonIndex = MouseButton.Left,
                    Pressed = true,
                });
                Input.ParseInputEvent(new InputEventMouseButton
                {
                    Position = startCenter,
                    GlobalPosition = startCenter,
                    ButtonIndex = MouseButton.Left,
                    Pressed = false,
                });
                _startInputClicked = true;
                _state = 1;
                _frame = 0;
                break;

            case 1:
                _frame++;
                if (_frame > StartupFrameLimit)
                    throw new InvalidOperationException("The pond did not start.");
                var started = ui.SmokeStats();
                if (started.phase is DemoKeys.PhaseRunning or DemoKeys.PhaseStarting && started.creatures > 0)
                {
                    if (_startInputClicked)
                    {
                        _startInputClicked = false;
                        GD.Print("DEMO_START_INPUT_OK");
                    }

                    if (HasFoodOutsidePond())
                        throw new InvalidOperationException("A food entity spawned outside the pond boundary.");
                    if (!_cameraTested)
                    {
                        var view = _entry.WorldView;
                        var startScale = view.ViewScale;
                        view.ZoomAt(EvolutionWorldView.PondCenter, 1.25f);
                        if (view.ViewScale <= startScale)
                            throw new InvalidOperationException("Camera zoom-in did not change the view scale.");
                        var startFocus = view.Focus;
                        view.Pan(new Vector2(24f, 0f));
                        if (view.Focus == startFocus)
                            throw new InvalidOperationException("Camera pan did not change the focus.");
                        view.ResetView();
                        if (Mathf.Abs(view.ViewScale - view.FitViewScale) > 0.001f)
                            throw new InvalidOperationException("Camera reset did not restore the fit scale.");
                        view.RestoreDefaultView();
                        _cameraTested = true;
                        GD.Print("DEMO_CAMERA_OK");
                    }

                    if (!_spedUp)
                    {
                        ui.SetSmokeSpeed(8);
                        _spedUp = true;
                    }

                    _state = 2;
                    _frame = 0;
                }
                else if (started.phase == DemoKeys.PhaseExtinct)
                    throw new InvalidOperationException("The pond went extinct before the smoke run.");
                break;

            case 2:
                _frame++;
                if (_frame > RunningFrameLimit)
                    throw new InvalidOperationException("The pond did not accumulate simulation time.");
                var running = ui.SmokeStats();
                AssertWithinCaps(running);
                var generationDeadline = MathF.Max(_targetSeconds, MinimumSmokeGenerationSeconds);
                if (_spedUp && CampaignSmokeGate.ShouldWaitForGeneration(
                    running.time, _targetSeconds, generationDeadline,
                    running.generation, running.creatures))
                {
                    if (_frame % 30 == 0 && HasFoodOutsidePond())
                        throw new InvalidOperationException("A food entity left the pond boundary during the smoke run.");
                    break;
                }
                if (!_gameShotTaken)
                {
                    _gameShotTaken = true;
                    Capture("game.png");
                }
                if (!_diversityShotTaken
                    && !string.IsNullOrEmpty(_screenshotDir)
                    && !string.Equals(DisplayServer.GetName(), "headless", StringComparison.Ordinal)
                    && ui.TryGetVisibleButtonCenter("Diversity", out var diversityCenter))
                {
                    _diversityShotTaken = true;
                    diversityCenter = ToWindowPosition(diversityCenter);
                    Input.ParseInputEvent(new InputEventMouseMotion
                    {
                        Position = diversityCenter,
                        GlobalPosition = diversityCenter,
                    });
                    Input.ParseInputEvent(new InputEventMouseButton
                    {
                        Position = diversityCenter,
                        GlobalPosition = diversityCenter,
                        ButtonIndex = MouseButton.Left,
                        Pressed = true,
                    });
                    Input.ParseInputEvent(new InputEventMouseButton
                    {
                        Position = diversityCenter,
                        GlobalPosition = diversityCenter,
                        ButtonIndex = MouseButton.Left,
                        Pressed = false,
                    });
                    _state = 20;
                    _frame = 0;
                    break;
                }
                if (running.creatures == 0)
                    throw new InvalidOperationException("The pond went extinct during the smoke run.");
                _savedPopulation = running.creatures;
                _savedTime = running.time;
                ui.SaveSmokeGame(SmokeSlot);
                _state = 3;
                _frame = 0;
                break;

            case 20:
                _frame++;
                if (_frame < 8)
                    break;
                Capture("diversity.png");
                ui.CloseSmokePanel();
                _state = 2;
                _frame = 0;
                break;

            case 3:
                _frame++;
                if (_frame > StartupFrameLimit)
                    throw new InvalidOperationException("Smoke save did not complete.");
                if (ui.IsBusyForSmoke)
                    break;
                if (!_entry.Context.Persistence.Save.ListSaves().Contains(SmokeSlot, StringComparer.Ordinal))
                    throw new InvalidOperationException("Smoke save is missing.");
                ui.LoadSmokeGame(SmokeSlot);
                _state = 4;
                _frame = 0;
                break;

            case 4:
                _frame++;
                if (_frame > StartupFrameLimit)
                    throw new InvalidOperationException("Smoke load did not complete.");
                if (ui.IsBusyForSmoke)
                    break;
                var restored = ui.SmokeStats();
                AssertWithinCaps(restored);
                if (restored.creatures == 0)
                    throw new InvalidOperationException("Loaded pond has no creatures.");
                if (restored.generation < 1)
                    throw new InvalidOperationException("The smoke run did not reach generation 1 (the second generation).");
                if (restored.time + 0.01f < _savedTime)
                    throw new InvalidOperationException(
                        $"Loaded time regressed: saved={_savedTime:0.0}, restored={restored.time:0.0}.");
                _restoredCreatures = restored.creatures;
                _restoredGeneration = restored.generation;
                _restoredTime = restored.time;
                _restoredFood = restored.food;
                if (_campaignStrategy is not null && _campaignFresh)
                    _entry.Session.Runtime.ResetCampaignProgression();
                ui.SetSmokeCheckpointInterval(_checkpointInterval);
                ui.StartSmokeGame(_smokeSeed, _smokeMode);
                _state = 5;
                _frame = 0;
                break;

            case 5:
                _frame++;
                if (_frame > StartupFrameLimit)
                    throw new InvalidOperationException("A fresh pond did not start after loading a save.");
                if (ui.IsBusyForSmoke)
                    break;
                var reset = ui.SmokeStats();
                if (reset.phase is not (DemoKeys.PhaseRunning or DemoKeys.PhaseStarting) || reset.creatures == 0)
                    break;
                if (reset.time > 5f)
                    throw new InvalidOperationException($"Fresh pond time did not reset (t={reset.time:0.0}).");
                _fastForwardStartTime = reset.time;
                _resetPopulation = reset.creatures;
                ui.StartFastForwardForSmoke(_fastForwardTarget);
                _state = 6;
                _frame = 0;
                break;

            case 6:
                _frame++;
                var checkpointCount = IterateCheckpointSchedule.Marks(
                    0f, _fastForwardTarget, _checkpointInterval).Count;
                var fastForwardFrameLimit = Math.Max(
                    StartupFrameLimit * 4,
                    (int)(_fastForwardTarget / Tuning.SimulationTickSeconds)
                    + (StartupFrameLimit * 4) + (checkpointCount * 120));
                if (_frame > fastForwardFrameLimit)
                    throw new InvalidOperationException("Timed iteration did not complete.");
                if (ui.IsFastForwardingForSmoke)
                    break;
                var fastForwarded = ui.SmokeStats();
                AssertWithinCaps(fastForwarded);
                if (_switchSmokePhase == 0 && fastForwarded.time < _fastForwardStartTime + 2f)
                    throw new InvalidOperationException("Timed iteration did not advance simulation time.");
                var expectedCheckpoints = _checkpointsVerified ? _verifiedCheckpoints : VerifyIterateCheckpoints();
                _expectedCheckpoints = expectedCheckpoints;
                _fastForwardedTime = fastForwarded.time;
                if (!RunForegroundSwitchSmoke())
                    break;
                RunManualBoxSmoke();
                if (!string.IsNullOrWhiteSpace(_benchmarkSaveSlot))
                {
                    RunMigrationSmoke();
                    ui.SaveSmokeGame(_benchmarkSaveSlot);
                    _savedPopulation = fastForwarded.creatures;
                    _savedTime = fastForwarded.time;
                    _state = 7;
                    _frame = 0;
                    break;
                }

                RunMigrationSmoke();
                ValidateMigratedAfterLoad();
                ValidateBoxTopology();
                _continueTargetTime = ReadContinueTargetTime();
                ui.ContinueSmokeGame();
                _state = 21;
                _frame = 0;
                break;

            case 21:
                _frame++;
                if (_frame > StartupFrameLimit * 4)
                    throw new InvalidOperationException("Continue did not complete.");
                if (ui.IsBusyForSmoke)
                    break;
                var continued = ui.SmokeStats();
                if (Math.Abs(continued.time - _continueTargetTime) > 1.5f)
                    throw new InvalidOperationException(
                        $"Continue loaded the wrong save (expected t={_continueTargetTime:0.0}, found t={continued.time:0.0}).");
                GD.Print($"DEMO_CONTINUE_OK slot_time={continued.time:0.0}");
                PrintCampaignSummary();
                GD.Print($"DEMO_SMOKE_OK population={_restoredCreatures} saved_population={_savedPopulation} " +
                    $"generation={_restoredGeneration} time={_restoredTime:0.0} food={_restoredFood} " +
                    $"reset_population={_resetPopulation} fast_forward_time={_fastForwardedTime:0.0} " +
                    $"purchases={_campaignPurchases} " +
                    $"checkpoints={_expectedCheckpoints}");
                GetTree().Quit(0);
                break;

            case 7:
                _frame++;
                if (_frame > StartupFrameLimit * 4)
                    throw new InvalidOperationException("Benchmark save did not complete.");
                if (ui.IsBusyForSmoke)
                    break;
                if (!_entry.Context.Persistence.Save.ListSaves().Contains(_benchmarkSaveSlot, StringComparer.Ordinal))
                    throw new InvalidOperationException("Benchmark save is missing.");
                AssertSaveWrittenByThisRun(_benchmarkSaveSlot);
                ValidateMigratedAfterLoad();
                ValidateBoxTopology();
                PrintCampaignSummary();
                GD.Print($"DEMO_BENCHMARK_OK seed={_smokeSeed} population={_savedPopulation} time={_savedTime:0.0} " +
                    $"slot={_benchmarkSaveSlot} checkpoints={_verifiedCheckpoints} " +
                    $"purchases={_campaignPurchases}");
                GetTree().Quit(0);
                break;
        }
    }

    private void PrintCampaignSummary()
    {
        if (_campaignStrategy is not { } strategy)
            return;
        var runtime = _entry.Session.Runtime;
        GD.Print($"DEMO_CAMPAIGN seed={_smokeSeed} strategy={strategy} " +
            $"enrichment={_allowEnrichment} predation={_allowPredation} " +
            $"points={runtime.Progression.Points} " +
            $"milestones={runtime.Progression.CompletedMilestones.Count} " +
            $"unlocks={runtime.Progression.UnlockedIds.Count} " +
            $"purchases={_campaignPurchases} " +
            $"firstPurchase={_firstPurchaseTime:0.###} lastPurchase={_lastPurchaseTime:0.###} " +
            $"mode={runtime.Progression.Mode}");
        AssertCameraFit();
    }

    private void TryCampaignPurchases()
    {
        if (_campaignStrategy is not { } strategy)
            return;
        var controller = _entry.Ui.GameplayController;
        if (controller is null)
            return;
        var time = controller.TryGetData<float>(DemoKeys.Time) is { found: true } timeData
            ? timeData.value
            : 0f;
        if (_nextPurchaseTime < 0f)
            _nextPurchaseTime = time + _purchaseInterval;
        if (time + 0.0001f < _nextPurchaseTime)
            return;
        var runtime = _entry.Session.Runtime;
        var options = new CampaignPurchaseOptions(_allowEnrichment, _allowPredation);
        var purchased = false;
        while (CampaignPurchasePolicy.Decide(runtime, strategy, options) is { } decision)
        {
            var pointsBefore = runtime.Progression.Points;
            if (!runtime.TryUnlock(decision.UnlockId))
                break;
            RecordPurchase(time, strategy, decision, pointsBefore, runtime.Progression.Points);
            purchased = true;
            if (strategy is CampaignPurchaseStrategy.Planned or CampaignPurchaseStrategy.Cheapest)
                break;
        }

        if (purchased)
            _entry.Ui.RefreshCampaignWorld();
        _nextPurchaseTime = strategy == CampaignPurchaseStrategy.Greedy
            ? time
            : time + _purchaseInterval;
    }

    private void RecordPurchase(
        float time,
        CampaignPurchaseStrategy strategy,
        CampaignPurchaseDecision decision,
        long pointsBefore,
        long pointsAfter)
    {
        _campaignPurchases++;
        if (_firstPurchaseTime < 0f)
            _firstPurchaseTime = time;
        _lastPurchaseTime = time;
        var line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{time:0.###},{strategy},{decision.UnlockId},{decision.Cost},{pointsBefore},{pointsAfter}");
        GD.Print($"DEMO_CAMPAIGN_PURCHASE {line}");
        if (_purchaseLogPath is not { } path)
            return;
        if (!_purchaseLogStarted)
        {
            File.AppendAllText(path,
                "time,strategy,unlock,cost,points_before,points_after" + System.Environment.NewLine);
            _purchaseLogStarted = true;
        }

        File.AppendAllText(path, line + System.Environment.NewLine);
    }

    private bool RunForegroundSwitchSmoke()
    {
        var manager = _entry.Runtime.SessionManager;
        var foreground = manager.ForegroundSession;
        switch (_switchSmokePhase)
        {
            case 0:
                if (!_switchPanelOpened)
                {
                    _switchPanelOpened = true;
                    Input.ParseInputEvent(new InputEventKey
                    {
                        Keycode = Key.G,
                        Pressed = true,
                    });
                }

                _entry.Context.Persistence.Save.RequestSwapForegroundLevel("box_meadow");
                _switchSmokePhase = 1;
                _switchSmokeWait = 0;
                return false;
            case 1:
                _switchSmokeWait++;
                if (_switchSmokeWait > StartupFrameLimit)
                    throw new InvalidOperationException("Foreground switch to meadow did not complete.");
                if (foreground?.LevelId != "box_meadow")
                    return false;
                _entry.Context.Persistence.Save.RequestSwapForegroundLevel("pond");
                _switchSmokePhase = 2;
                _switchSmokeWait = 0;
                return false;
            case 2:
                _switchSmokeWait++;
                if (_switchSmokeWait > StartupFrameLimit)
                    throw new InvalidOperationException("Foreground switch back to pond did not complete.");
                if (foreground?.LevelId != "pond")
                    return false;
                _entry.Session.EnsureTopology(createDefaultBackground: true);
                _switchSmokePhase = 3;
                _switchSmokeWait = 0;
                return false;
            case 3:
                _switchSmokeWait++;
                if (_switchSmokeWait > StartupFrameLimit)
                    throw new InvalidOperationException("Restored meadow did not start.");
                var meadow = _entry.Session.TryGetBox("meadow")?.Controller;
                if (meadow is null || ReadFloat(meadow, DemoKeys.Time) <= 0f)
                    return false;
                _pauseMeadowTime = ReadFloat(meadow, DemoKeys.Time);
                var pondController = _entry.Session.ForegroundBox.Controller!;
                pondController.SetData(DemoKeys.Paused, false);
                _pausePondTime = ReadFloat(pondController, DemoKeys.Time);
                meadow.SetData(DemoKeys.Paused, true);
                _pauseWait = 0;
                _switchSmokePhase = 4;
                return false;
            case 4:
                _pauseWait++;
                if (_pauseWait > StartupFrameLimit)
                    throw new InvalidOperationException("Paused meadow did not stay paused.");
                var pausedMeadow = _entry.Session.TryGetBox("meadow")?.Controller;
                if (pausedMeadow is null || ReadFloat(pausedMeadow, DemoKeys.Time) != _pauseMeadowTime)
                    throw new InvalidOperationException("Pausing the meadow did not stop its simulation.");
                if (_pauseWait < 12)
                    return false;
                var pond = _entry.Session.ForegroundBox.Controller;
                var pondTime = pond is null ? 0f : ReadFloat(pond, DemoKeys.Time);
                if (pond is null || pondTime <= _pausePondTime)
                    throw new InvalidOperationException(
                        $"Pausing the meadow stopped the foreground pond " +
                        $"(time={pondTime:0.00}, pause={_pausePondTime:0.00}, " +
                        $"phase={(pond is null ? "?" : ReadString(pond, DemoKeys.Phase, "?"))}, " +
                        $"paused={(pond is not null && ReadBool(pond, DemoKeys.Paused, false))}).");
                pausedMeadow.SetData(DemoKeys.Paused, false);
                _pauseWait = 0;
                _switchSmokePhase = 5;
                return false;
            case 5:
                _pauseWait++;
                if (_pauseWait > StartupFrameLimit)
                    throw new InvalidOperationException("Resumed meadow did not advance.");
                var resumed = _entry.Session.TryGetBox("meadow")?.Controller;
                if (resumed is null || ReadFloat(resumed, DemoKeys.Time) <= _pauseMeadowTime)
                    return false;
                _switchSmokePhase = 6;
                GD.Print("DEMO_FOREGROUND_SWITCH_OK");
                GD.Print("DEMO_BOX_SYNC_PAUSE_OK");
                return true;
            default:
                return true;
        }
    }

    private static float ReadFloat(ISndEntity entity, string key) =>
        entity.TryGetData<float>(key) is { found: true } value ? value.value : 0f;

    private static string ReadString(ISndEntity entity, string key, string fallback) =>
        entity.TryGetData<string>(key) is { found: true, value: { } value } ? value : fallback;

    private static bool ReadBool(ISndEntity entity, string key, bool fallback) =>
        entity.TryGetData<bool>(key) is { found: true } value ? value.value : fallback;

    private void RunManualBoxSmoke()
    {
        var source = _entry.Session.TryGetBox("pond")
            ?? throw new InvalidOperationException("Manual-box smoke has no source box.");
        var creature = source.Session.GetEntities().FirstOrDefault(entity =>
            string.Equals(entity.TryGetData<string>(DemoKeys.Kind) is { found: true } kind ? kind.value : null,
                DemoKeys.CreatureKind, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("Manual-box smoke has no source creature.");
        var box = _entry.Session.CreateBackgroundBox(
            "manual_smoke", _entry.Session.DefaultProfile, _smokeSeed + 17, manualInitialPopulation: true);
        if (box.Controller is not { } controller
            || controller.TryGetData<bool>(DemoKeys.BoxManualStart) is not { found: true, value: true })
            throw new InvalidOperationException("Manual-start box did not record its seed mode.");
        var copy = BoxMigration.Migrate(
            _entry.Session, source.Id, creature.Name, box.Id, removeSource: false);
        if (!copy.Success || copy.MigrantName is null)
            throw new InvalidOperationException($"Manual box seed failed: {copy.Reason}.");
        if (box.Session.FindByName(copy.MigrantName) is null)
            throw new InvalidOperationException("Seeded creature is missing from the manual box.");
        _entry.Session.RemoveBox(box.Id);
        if (_entry.Session.TryGetBox(box.Id) is not null)
            throw new InvalidOperationException("Manual box was not deleted.");
        GD.Print("DEMO_MANUAL_BOX_OK");
    }

    private void RunMigrationSmoke()
    {
        var source = _entry.Session.TryGetBox("pond")
            ?? throw new InvalidOperationException("Migration smoke has no source box.");
        var target = _entry.Session.TryGetBox("meadow")
            ?? throw new InvalidOperationException("Migration smoke has no destination box.");
        var creature = source.Session.GetEntities().FirstOrDefault(entity =>
            string.Equals(entity.TryGetData<string>(DemoKeys.Kind) is { found: true } kind ? kind.value : null,
                DemoKeys.CreatureKind, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("Migration smoke has no source creature.");
        var genome = creature.TryGetData<string>(DemoKeys.BodyGenome) is { found: true } data
            ? data.value
            : throw new InvalidOperationException("Source creature has no genome.");
        var rootLineage = creature.TryGetData<int>(DemoKeys.RootLineage) is { found: true } root
            ? root.value
            : throw new InvalidOperationException("Source creature has no root lineage.");
        var result = BoxMigration.Migrate(_entry.Session, source.Id, creature.Name, target.Id);
        if (!result.Success || result.MigrantName is null)
            throw new InvalidOperationException($"Migration failed: {result.Reason}.");
        var migrant = target.Session.FindByName(result.MigrantName)
            ?? throw new InvalidOperationException("Migrated creature is missing in the destination.");
        if (migrant.TryGetData<string>(DemoKeys.BodyGenome) is not { found: true } migrated
            || !string.Equals(migrated.value, genome, StringComparison.Ordinal))
            throw new InvalidOperationException("Migrated genome changed in transit.");
        if (migrant.TryGetData<string>(DemoKeys.RootOriginBox) is not { found: true } origin
            || !string.Equals(origin.value, source.Id, StringComparison.Ordinal))
            throw new InvalidOperationException("Migrated root origin was not preserved.");
        var same = BoxMigration.Migrate(_entry.Session, source.Id, creature.Name, source.Id);
        if (same.Success)
            throw new InvalidOperationException("Same-box migration must be rejected.");
        _migrationMigrantName = result.MigrantName;
        _migrationGenome = genome;
        _migrationSourceBox = source.Id;
        _migrationRootLineage = rootLineage;
        GD.Print($"DEMO_MIGRATION_OK from={source.Id} to={target.Id} name={result.MigrantName}");
    }

    private void ValidateMigratedAfterLoad()
    {
        if (_migrationMigrantName is null || _migrationGenome is null || _migrationSourceBox is null)
            throw new InvalidOperationException("Migration smoke state is missing.");
        var target = _entry.Session.TryGetBox("meadow")
            ?? throw new InvalidOperationException("Migration smoke lost the destination box.");
        var migrant = target.Session.FindByName(_migrationMigrantName)
            ?? throw new InvalidOperationException("Migrated creature did not survive save/load.");
        if (migrant.TryGetData<string>(DemoKeys.BodyGenome) is not { found: true } genome
            || !string.Equals(genome.value, _migrationGenome, StringComparison.Ordinal))
            throw new InvalidOperationException("Migrated genome changed across save/load.");
        if (migrant.TryGetData<string>(DemoKeys.RootOriginBox) is not { found: true } origin
            || !string.Equals(origin.value, _migrationSourceBox, StringComparison.Ordinal))
            throw new InvalidOperationException("Migrated root origin changed across save/load.");
        if (migrant.TryGetData<int>(DemoKeys.RootLineage) is not { found: true } root
            || root.value != _migrationRootLineage)
            throw new InvalidOperationException("Migrated root lineage changed across save/load.");
        GD.Print($"DEMO_MIGRATION_RESTORED name={_migrationMigrantName}");
    }

    private void ValidateBoxTopology()
    {
        var sessions = _entry.Runtime.SessionManager;
        var boxes = _entry.Session.Boxes
            .Where(box => box.IsForeground
                ? ReferenceEquals(sessions.ForegroundSession, box.Session)
                : ReferenceEquals(sessions.TryGet(box.LevelId), box.Session))
            .ToArray();
        if (boxes.Length < 2)
            throw new InvalidOperationException(
                $"Multi-box smoke expected 2 live boxes, found {boxes.Length}; " +
                $"registered={string.Join(',', _entry.Session.Boxes.Select(box => box.LevelId))}; " +
                $"sessions={string.Join(',', sessions.Keys)}.");
        if (boxes.Select(static box => box.RootBase).Distinct().Count() != boxes.Length)
            throw new InvalidOperationException("Ecology boxes share a root-lineage namespace.");
        foreach (var box in boxes)
        {
            var controller = box.Controller
                ?? throw new InvalidOperationException($"Box '{box.Id}' has no controller.");
            var time = controller.TryGetData<float>(DemoKeys.Time) is { found: true } value ? value.value : 0f;
            if (time <= 0f)
                throw new InvalidOperationException(
                    $"Box '{box.Id}' did not advance time " +
                    $"(session={box.Session.LevelId}, ref={ReferenceEquals(sessions.TryGet(box.LevelId), box.Session)}, " +
                    $"fg={box.IsForeground}, entities={box.Session.GetEntities().Count}).");
        }

        GD.Print($"DEMO_BOXES count={boxes.Length} " + string.Join(' ', boxes.Select(box =>
            $"{box.Id}:{box.RootBase}:{box.Session.GetEntities().Count}")));
    }

    private void AssertSaveWrittenByThisRun(string slot)
    {
        var saveRoot = ProjectSettings.GlobalizePath(DemoEntry.SaveRoot);
        var slotRoot = Path.Combine(saveRoot, $"save_{slot}");
        var scene = (Directory.Exists(slotRoot)
            ? Directory.GetFiles(slotRoot, "snd_scene.json", SearchOption.AllDirectories).FirstOrDefault()
            : null)
            ?? throw new InvalidOperationException($"Save '{slot}' has no scene file.");
        if (File.GetLastWriteTimeUtc(scene) < _runStartedUtc.AddSeconds(-1d))
            throw new InvalidOperationException($"Save '{slot}' was not written by this run.");
    }

    private int VerifyIterateCheckpoints()
    {
        var marks = IterateCheckpointSchedule.Marks(
            _fastForwardStartTime, _fastForwardTarget, _checkpointInterval);
        if (marks.Count == 0)
        {
            _verifiedCheckpoints = 0;
            return 0;
        }

        var saves = _entry.Context.Persistence.Save.ListSaves();
        foreach (var mark in marks)
        {
            var slot = DemoUi.IterateCheckpointSlot(mark);
            if (!saves.Contains(slot, StringComparer.Ordinal))
                throw new InvalidOperationException($"Iterate checkpoint save '{slot}' is missing.");
            AssertSaveWrittenByThisRun(slot);
        }

        _verifiedCheckpoints = marks.Count;
        _checkpointsVerified = true;
        GD.Print($"DEMO_ITERATE_CHECKPOINTS count={marks.Count} " +
            $"first={DemoUi.IterateCheckpointSlot(marks[0])} last={DemoUi.IterateCheckpointSlot(marks[^1])}");
        return marks.Count;
    }
}
