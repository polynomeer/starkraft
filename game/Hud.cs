using System.Collections.Generic;
using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>Plain text status until the real HUD in step 3, enough to see modes, refusals and the result.</summary>
public partial class Hud : CanvasLayer
{
    private const float NoticeSeconds = 2.5f;

    private readonly Label _status = new() { Position = new Vector2(16, 12) };
    private readonly Label _notice = new();
    private readonly Label _overlay = new();
    private readonly DragBoxDrawer _drag = new();
    private MatchSession _session = null!;
    private InputController _input = null!;
    private float _noticeLeft;

    public void Build(MatchSession session, InputController input)
    {
        _session = session;
        _input = input;
        _drag.Input = input;
        AddChild(_drag);
        var theme = new Theme { DefaultFont = Fonts.Body(), DefaultFontSize = 18 };
        foreach (Label label in new[] { _status, _notice, _overlay })
        {
            label.Theme = theme;
            label.MouseFilter = Control.MouseFilterEnum.Ignore;
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", 6);
            AddChild(label);
        }

        _notice.AddThemeFontSizeOverride("font_size", 22);
        _overlay.AddThemeFontSizeOverride("font_size", 30);
        Centre(_notice, 0.78f);
        Centre(_overlay, 0.4f);
        session.AfterTick += ShowRejection;
    }

    public void ShowNotice(string text)
    {
        _notice.Text = text;
        _noticeLeft = NoticeSeconds;
    }

    public override void _Process(double delta)
    {
        _noticeLeft -= (float)delta;
        if (_noticeLeft <= 0f)
        {
            _notice.Text = "";
        }

        ResourceStockpile stock = _session.Simulation.World.Stockpile(_session.LocalPlayer);
        _status.Text = $"광석 {stock.Ore}  가스 {stock.Gas}  |  {_session.Simulation.Tick / Simulation.TicksPerSecond}초  |  {Engine.GetFramesPerSecond()} FPS"
            + $"\n선택 {_input.Selection.Ids.Count}{Texts.ModeHint(_input.Armed, _input.BuildTypeId)}";
        _overlay.Text = OverlayText();
        _drag.QueueRedraw();
    }

    private string OverlayText()
    {
        World world = _session.Simulation.World;
        if (_input.PauseOverlayOpen)
        {
            return "메뉴\nEsc로 돌아가기";
        }

        if (_input.HelpOverlayOpen)
        {
            return Texts.Help;
        }

        if (world.MatchEnded)
        {
            return world.WinnerFaction == null ? "무승부" : world.WinnerFaction == _session.LocalPlayer ? "승리" : "패배";
        }

        return _session.Paused ? "일시정지\nSpace로 계속" : "";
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

    private static void Centre(Label label, float height)
    {
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AnchorLeft = 0f;
        label.AnchorRight = 1f;
        label.AnchorTop = height;
        label.AnchorBottom = height;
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

public static class Fonts
{
    public static Font Body() => new SystemFont
    {
        FontNames = new[] { "Apple SD Gothic Neo", "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR" },
    };
}
