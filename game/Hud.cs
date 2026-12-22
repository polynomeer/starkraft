using System;
using System.Collections.Generic;
using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>Top bar, minimap, selection, commands, notices and overlays. Panels have fixed sizes and the map keeps the space between them.</summary>
public partial class Hud : CanvasLayer
{
    public const float TopHeight = 44f;
    public const float BottomHeight = 208f;
    private const float NoticeSeconds = 2.5f;
    private const double RefreshSeconds = 0.05;

    private readonly Label _ore = HudTheme.FixedText(16, HudTheme.Ink, 64);
    private readonly Label _gas = HudTheme.FixedText(16, HudTheme.Ink, 64);
    private readonly Label _clock = HudTheme.FixedText(18, HudTheme.GoldBright, 70);
    private readonly Label _status = HudTheme.FixedText(14, HudTheme.Paper, 150);
    private readonly Label _debug = HudTheme.FixedText(12, HudTheme.Muted, 190);
    private readonly Label _notice = HudTheme.Text("", 20, HudTheme.Paper);
    private readonly DragBoxDrawer _drag = new();
    private MatchSession _session = null!;
    private InputController _input = null!;
    private float _noticeLeft;
    private double _untilRefresh;

    public CommandCard Commands { get; } = new();
    public SelectionPanel SelectionPanel { get; } = new();
    public Minimap Minimap { get; } = new() { CustomMinimumSize = new Vector2(304, 152) };
    public Control BottomBar { get; private set; } = null!;
    public Overlays Overlays { get; } = new();

    public void Build(Main main, Hotkeys hotkeys, Art art, Action restart, Action quit)
    {
        _session = main.Session;
        _input = main.Input;
        _drag.Input = _input;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = HudTheme.Create() };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);
        root.AddChild(_drag);
        root.AddChild(BuildNotice());
        root.AddChild(BuildTopBar());
        Minimap.Build(_session, main.World, _input, main.Camera);
        BottomBar = BuildBottomBar();
        root.AddChild(BottomBar);
        SelectionPanel.Build(_session, _input, art);
        Commands.Build(new CommandPanel(_session, _input, hotkeys), _input);
        root.AddChild(Overlays);
        Overlays.Build(_session, _input, restart, quit);
        _debug.Visible = false;
        _session.AfterTick += ShowRejection;
        Refresh();
    }

    public void ToggleDebug() => _debug.Visible = !_debug.Visible;

    public void ShowNotice(string text)
    {
        _notice.Text = text;
        _noticeLeft = NoticeSeconds;
    }

    public override void _Process(double delta)
    {
        _noticeLeft -= (float)delta;
        _notice.Visible = _noticeLeft > 0f;
        _drag.QueueRedraw();
        _untilRefresh -= delta;
        if (_untilRefresh <= 0)
        {
            Refresh();
        }
    }

    /// <summary>Runs twenty times a second, as often as the match can change, and right after input.</summary>
    public void Refresh()
    {
        _untilRefresh = RefreshSeconds;
        ResourceStockpile stock = _session.Simulation.World.Stockpile(_session.LocalPlayer);
        _ore.Text = stock.Ore.ToString("N0");
        _gas.Text = stock.Gas.ToString("N0");
        int seconds = _session.Simulation.Tick / Simulation.TicksPerSecond;
        _clock.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        _status.Text = Texts.Status(_session, _input);
        if (_debug.Visible)
        {
            _debug.Text = $"틱 {_session.Simulation.Tick}  {Engine.GetFramesPerSecond():0} FPS";
        }

        SelectionPanel.Refresh();
        Commands.Refresh();
        Overlays.Refresh();
        Minimap.QueueRedraw();
    }

    private Control BuildTopBar()
    {
        var bar = new PanelContainer { AnchorRight = 1f, OffsetBottom = TopHeight, MouseForcePassScrollEvents = false };
        bar.AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Wood, HudTheme.Gold, 0));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        bar.AddChild(row);
        row.AddChild(HudTheme.Text("삼재", 24, HudTheme.Paper, display: true));
        row.AddChild(ResourceChip(Texts.Ore, _ore));
        row.AddChild(ResourceChip(Texts.Gas, _gas));
        row.AddChild(_clock);
        row.AddChild(_status);
        row.AddChild(_debug);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        row.AddChild(HudTheme.PlainButton("조작법 F1", () => _input.Perform(new GameAction.ToggleHelp())));
        row.AddChild(HudTheme.PlainButton("일시정지 Space", () => _input.Perform(new GameAction.TogglePause())));
        row.AddChild(HudTheme.PlainButton("메뉴", OpenMenu));
        return bar;
    }

    /// <summary>The button opens the menu directly; Escape would first cancel a mode and clear the selection.</summary>
    public void OpenMenu()
    {
        _input.OpenPauseOverlay();
        Refresh();
    }

    private static Control ResourceChip(string name, Label value)
    {
        PanelContainer chip = HudTheme.Panel(HudTheme.Paper, HudTheme.Gold, 3);
        var row = new HBoxContainer();
        chip.AddChild(row);
        row.AddChild(HudTheme.Text(name, 12, HudTheme.InkSoft));
        value.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(value);
        return chip;
    }

    private Control BuildBottomBar()
    {
        var bar = new PanelContainer { AnchorTop = 1f, AnchorRight = 1f, AnchorBottom = 1f, OffsetTop = -BottomHeight, MouseForcePassScrollEvents = false };
        bar.AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Wood, HudTheme.Gold, 1, 0, 9));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        bar.AddChild(row);
        PanelContainer frame = HudTheme.Panel(HudTheme.WoodDeep, HudTheme.Gold, 4);
        frame.AddChild(Minimap);
        row.AddChild(frame);
        row.AddChild(SelectionPanel);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        row.AddChild(Commands);
        return bar;
    }

    private Label BuildNotice()
    {
        _notice.AddThemeColorOverride("font_outline_color", Colors.Black);
        _notice.AddThemeConstantOverride("outline_size", 6);
        _notice.HorizontalAlignment = HorizontalAlignment.Center;
        _notice.AnchorRight = 1f;
        _notice.AnchorTop = 1f;
        _notice.AnchorBottom = 1f;
        _notice.OffsetTop = -BottomHeight - 44f;
        _notice.OffsetBottom = -BottomHeight - 12f;
        return _notice;
    }

    private void ShowRejection(IReadOnlyList<CommandResult> results)
    {
        foreach (CommandResult result in results)
        {
            if (!result.Accepted)
            {
                ShowNotice(Texts.Of(result));
            }
        }
    }

    private sealed partial class DragBoxDrawer : Node2D
    {
        public InputController Input { get; set; } = null!;

        public override void _Draw()
        {
            if (Input.VisibleDrag is DragBox box)
            {
                Rect2 rect = new Rect2(box.Start.X, box.Start.Y, box.End.X - box.Start.X, box.End.Y - box.Start.Y).Abs();
                DrawRect(rect, new Color(0.5f, 0.82f, 0.54f, 0.15f));
                DrawRect(rect, new Color("7fd08a"), false, 1.5f);
            }
        }
    }
}
