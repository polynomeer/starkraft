using System;
using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>The pause menu, the help page and the result. The first two cover the screen and take every click.</summary>
public partial class Overlays : Control
{
    private MatchSession _session = null!;
    private InputController _input = null!;
    private Control _shade = null!;
    private Control _pause = null!;
    private Control _help = null!;
    private Control _result = null!;
    private Label _resultText = null!;
    private Button _hold = null!;

    public void Build(MatchSession session, InputController input, Action restart, Action quit)
    {
        _session = session;
        _input = input;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _shade = new ColorRect { Color = new Color(0f, 0f, 0f, 0.55f), MouseFilter = MouseFilterEnum.Stop, MouseForcePassScrollEvents = false };
        _shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_shade);

        void Close() => input.Perform(new GameAction.Escape());
        _hold = HudTheme.PlainButton("", () => session.Paused = !session.Paused);
        _pause = Page("메뉴", HudTheme.PlainButton("계속하기 (Esc)", Close), _hold, HudTheme.PlainButton("다시 시작", restart), HudTheme.PlainButton("끝내기", quit));
        _help = Page("조작법", HudTheme.Text(Texts.Help, 16, HudTheme.Ink), HudTheme.PlainButton("닫기 (F1)", Close));
        _resultText = HudTheme.Text("", 34, HudTheme.Ink, display: true);
        _resultText.HorizontalAlignment = HorizontalAlignment.Center;
        _result = Page("경기 종료", _resultText, HudTheme.PlainButton("다시 시작", restart), HudTheme.PlainButton("끝내기", quit));
        Refresh();
    }

    public bool IsPauseShown => _pause.Visible;
    public bool IsResultShown => _result.Visible;

    /// <summary>For the layout test: the shade fills the screen and the open page sits in the middle of it.</summary>
    public bool CoversAndCentres(Rect2 screen)
    {
        Rect2 page = (_pause.Visible ? _pause : _help).GetChild<Control>(0).GetGlobalRect();
        return _shade.Visible && _shade.GetGlobalRect().IsEqualApprox(screen) && screen.Encloses(page)
            && page.GetCenter().DistanceTo(screen.GetCenter()) < 2f;
    }

    public void Refresh()
    {
        World world = _session.Simulation.World;
        _pause.Visible = _input.PauseOverlayOpen;
        _help.Visible = _input.HelpOverlayOpen;
        _shade.Visible = _input.OverlayOpen;
        _result.Visible = world.MatchEnded && !_input.OverlayOpen;
        _hold.Text = _session.Paused ? "일시정지 풀기" : "일시정지";
        _resultText.Text = world.WinnerFaction == null ? "무승부" : world.WinnerFaction == _session.LocalPlayer ? "승리" : "패배";
    }

    private Control Page(string title, params Control[] rows)
    {
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        PanelContainer paper = HudTheme.Panel(HudTheme.Paper, HudTheme.Gold, 24);
        paper.MouseFilter = MouseFilterEnum.Stop;
        paper.MouseForcePassScrollEvents = false;
        centre.AddChild(paper);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(260, 0) };
        column.AddThemeConstantOverride("separation", 10);
        paper.AddChild(column);
        Label heading = HudTheme.Text(title, 26, HudTheme.Ink, display: true);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(heading);
        foreach (Control row in rows)
        {
            column.AddChild(row);
        }

        AddChild(centre);
        return centre;
    }
}
