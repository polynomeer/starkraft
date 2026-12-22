using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>Portrait, health, what it is doing, and either the build queue or the roster of a group. Its size never changes.</summary>
public partial class SelectionPanel : HBoxContainer
{
    private const int RosterColumns = 6;
    private const int RosterSlots = 12;
    private const float InfoWidth = 190f;

    private readonly TextureRect _portrait = HudTheme.Picture(new Vector2(110, 150));
    private readonly Label _title = HudTheme.FixedText(20, HudTheme.Ink, InfoWidth, display: true);
    private readonly Label _health = HudTheme.FixedText(13, HudTheme.Ink, InfoWidth);
    private readonly Label _activity = HudTheme.FixedText(13, HudTheme.InkSoft, InfoWidth);
    private readonly Label _queue = HudTheme.FixedText(13, HudTheme.InkSoft, InfoWidth);
    private readonly ProgressBar _healthBar = Bar();
    private readonly ProgressBar _workBar = Bar();
    private readonly RosterSlot[] _slots = new RosterSlot[RosterSlots];
    private readonly Label _page = HudTheme.FixedText(12, HudTheme.Muted, 200);
    private MatchSession _session = null!;
    private InputController _input = null!;
    private Art _art = null!;
    private Button _previous = null!;
    private Button _next = null!;
    private int[] _ids = Array.Empty<int>();
    private int _pageIndex;

    public void Build(MatchSession session, InputController input, Art art)
    {
        _session = session;
        _input = input;
        _art = art;
        AddThemeConstantOverride("separation", 10);
        PanelContainer frame = HudTheme.Panel(HudTheme.WoodDeep, HudTheme.Gold);
        frame.AddChild(_portrait);
        AddChild(frame);
        AddChild(BuildInfo());
        AddChild(BuildRoster());
        Refresh();
    }

    public Control FirstRosterSlot => _slots[0];

    public void Refresh()
    {
        SelectionSummary? summary = SelectionInfo.Summarise(_session.Simulation, _input.Selection);
        ShowSummary(summary);
        int[] ids = _input.Selection.Ids.ToArray();
        if (!ids.SequenceEqual(_ids))
        {
            bool shrank = ids.All(id => Array.BinarySearch(_ids, id) >= 0);
            _pageIndex = shrank ? _pageIndex : 0; // a death keeps the page, a new selection starts over
            _ids = ids;
        }

        ShowRoster();
    }

    private void ShowSummary(SelectionSummary? summary)
    {
        _portrait.Texture = summary == null ? null : _art.Sprite(summary.LeaderType).Texture;
        _title.Text = summary == null ? "선택 없음" : Texts.Entity(summary.LeaderType) + (summary.Count > 1 ? $" 외 {summary.Count - 1}" : "");
        _health.Text = summary == null ? "" : $"체력 {summary.Hp:N0} / {summary.MaxHp:N0}";
        _healthBar.Value = summary == null ? 0 : summary.Hp * 100.0 / Math.Max(1, summary.MaxHp);
        _activity.Text = summary == null ? "유닛이나 건물을 클릭하세요" : Texts.Of(summary.Activity);
        _queue.Text = summary == null || summary.Queue.Count == 0 ? "" : "대기열 " + string.Join(", ", summary.Queue.Select(entry => Texts.Entity(entry.Id)));
        float? work = summary == null ? null
            : summary.Activity == Activity.UnderConstruction ? summary.ConstructionProgress
            : summary.Queue.Count > 0 ? summary.Queue[0].Progress : null;
        _workBar.Value = (work ?? 0f) * 100f;
        _workBar.Modulate = work == null ? Colors.Transparent : Colors.White;
        _healthBar.Modulate = summary == null ? Colors.Transparent : Colors.White;
    }

    private void ShowRoster()
    {
        int pages = Math.Max(1, (_ids.Length + RosterSlots - 1) / RosterSlots);
        _pageIndex = Math.Clamp(_pageIndex, 0, pages - 1);
        World world = _session.Simulation.World;
        for (int i = 0; i < RosterSlots; i++)
        {
            int index = _pageIndex * RosterSlots + i;
            int id = _ids.Length > 1 && index < _ids.Length ? _ids[index] : 0;
            _slots[i].Show(id, id == 0 ? null : _art.Sprite(world.Tags.Get(id).TypeId).Texture, id == 0 ? null : world.Healths.Get(id));
        }

        _page.Text = _ids.Length > 1 ? $"{_ids.Length}개 선택" + (pages > 1 ? $"  {_pageIndex + 1}/{pages}" : "") : "";
        _previous.Visible = pages > 1;
        _next.Visible = pages > 1;
    }

    private PanelContainer BuildInfo()
    {
        PanelContainer paper = HudTheme.Panel(HudTheme.Paper, HudTheme.Gold, 9);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 3);
        paper.AddChild(column);
        foreach (Control row in new Control[] { _title, _health, _healthBar, _activity, _queue, _workBar })
        {
            column.AddChild(row);
        }

        return paper;
    }

    private VBoxContainer BuildRoster()
    {
        var column = new VBoxContainer();
        var header = new HBoxContainer { CustomMinimumSize = new Vector2(0, 26) };
        header.AddChild(_page);
        _previous = HudTheme.PlainButton("<", () => Turn(-1));
        _next = HudTheme.PlainButton(">", () => Turn(1));
        header.AddChild(_previous);
        header.AddChild(_next);
        column.AddChild(header);
        var grid = new GridContainer { Columns = RosterColumns };
        for (int i = 0; i < RosterSlots; i++)
        {
            _slots[i] = new RosterSlot();
            _slots[i].Build(id => _input.SelectOnly(id));
            grid.AddChild(_slots[i]);
        }

        column.AddChild(grid);
        return column;
    }

    private void Turn(int pages)
    {
        _pageIndex += pages;
        ShowRoster();
    }

    private static ProgressBar Bar() => new() { ShowPercentage = false, CustomMinimumSize = new Vector2(InfoWidth, 9), MouseFilter = MouseFilterEnum.Ignore };

    private sealed partial class RosterSlot : Button
    {
        private readonly TextureRect _picture = HudTheme.Picture(Vector2.Zero);
        private readonly ColorRect _bar = new() { Position = new Vector2(4, 57), MouseFilter = MouseFilterEnum.Ignore };
        private int _id;

        public void Build(Action<int> clicked)
        {
            CustomMinimumSize = new Vector2(48, 64);
            FocusMode = FocusModeEnum.None;
            AddThemeStyleboxOverride("disabled", HudTheme.Box(HudTheme.Slot, HudTheme.SlotBorder));
            _picture.Position = new Vector2(4, 4);
            _picture.Size = new Vector2(40, 50);
            AddChild(_picture);
            AddChild(_bar);
            Pressed += () => clicked(_id);
        }

        public void Show(int id, Texture2D? picture, Health? health)
        {
            _id = id;
            Disabled = id == 0;
            _picture.Texture = picture;
            float fraction = health == null ? 0f : Mathf.Clamp(health.Hp / (float)health.MaxHp, 0f, 1f);
            _bar.Size = new Vector2(40f * fraction, 3);
            _bar.Color = fraction > 0.35f ? HudTheme.Good : HudTheme.Bad;
        }
    }
}
