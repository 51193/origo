using System;
using System.Collections.Generic;
using Godot;

namespace Origo.EvolutionDemo;

/// <summary>
///     In-game Origo console drawer toggled with Backquote (~). Submits lines
///     through <c>ISndContext.Console.TrySubmitConsoleCommand</c> and displays
///     live output from <c>SubscribeConsoleOutput</c>.
/// </summary>
public partial class ConsoleOverlay : CanvasLayer
{
    private const int MaxLines = 60;
    private readonly DemoEntry _entry;
    private readonly List<string> _lines = [];
    private PanelContainer _panel = null!;
    private RichTextLabel _output = null!;
    private LineEdit _input = null!;
    private long _subscriptionId = -1;

    public ConsoleOverlay(DemoEntry entry)
    {
        _entry = entry;
        Layer = 15;
    }

    public bool IsOpen => _panel is not null && _panel.Visible;

    public override void _Ready()
    {
        _panel = new PanelContainer
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.02f, 0.045f, 0.07f, 0.94f),
            BorderColor = new Color(0.24f, 0.7f, 0.66f, 0.7f),
            BorderWidthBottom = 2,
            ContentMarginLeft = 14f,
            ContentMarginRight = 14f,
            ContentMarginTop = 10f,
            ContentMarginBottom = 10f,
        };
        _panel.AddThemeStyleboxOverride("panel", style);
        AddChild(_panel);
        _panel.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _panel.OffsetLeft = 0f;
        _panel.OffsetRight = 0f;
        _panel.OffsetTop = 0f;
        _panel.OffsetBottom = 280f;

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(column);

        var header = new Label
        {
            Text = "ORIGO CONSOLE (~ to close · try: help, pond_stats, pond_feed 25 toxic, pond_speed 4, pond_enrichment off)",
        };
        header.AddThemeFontSizeOverride("font_size", 12);
        header.AddThemeColorOverride("font_color", new Color(0.55f, 0.85f, 0.82f));
        column.AddChild(header);

        _output = new RichTextLabel
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ScrollFollowing = true,
            SelectionEnabled = true,
        };
        _output.AddThemeFontSizeOverride("normal_font_size", 13);
        column.AddChild(_output);

        _input = new LineEdit
        {
            PlaceholderText = "Enter Origo console command...",
            ClearButtonEnabled = true,
        };
        _input.TextSubmitted += OnCommandSubmitted;
        column.AddChild(_input);

        if (_entry.Context is not null)
            _subscriptionId = _entry.Context.Runtime.ConsoleAccess.SubscribeConsoleOutput(AppendLine);
    }

    public override void _ExitTree()
    {
        if (_subscriptionId >= 0 && _entry.Context is not null)
        {
            _entry.Context.Runtime.ConsoleAccess.UnsubscribeConsoleOutput(_subscriptionId);
            _subscriptionId = -1;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;
        if (key.Keycode == Key.Quoteleft)
        {
            Toggle();
            GetViewport().SetInputAsHandled();
        }
        else if (key.Keycode == Key.Escape && _panel.Visible)
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Toggle()
    {
        if (_panel.Visible)
            Close();
        else
            Open();
    }

    private void Open()
    {
        _panel.Visible = true;
        _input.GrabFocus();
    }

    private void Close()
    {
        _panel.Visible = false;
        _input.ReleaseFocus();
    }

    private void OnCommandSubmitted(string line)
    {
        var trimmed = line.Trim();
        _input.Clear();
        if (trimmed.Length == 0)
            return;

        AppendLine($"> {trimmed}");
        if (_entry.Context is null || !_entry.Context.Runtime.ConsoleAccess.TrySubmitConsoleCommand(trimmed))
            AppendLine("[error] Console input queue is unavailable.");
    }

    private void AppendLine(string line)
    {
        _lines.Add(line);
        if (_lines.Count > MaxLines)
            _lines.RemoveAt(0);
        if (_output is not null && GodotObject.IsInstanceValid(_output))
            _output.Text = string.Join('\n', _lines);
    }
}
