using System;
using System.Collections.Generic;
using Samjae.Core;

namespace Samjae.Game;

public enum ArmedMode : byte
{
    None = 0,
    Move,
    Attack,
    Patrol,
    Rally,
    Build,
}

[Flags]
public enum Modifiers : byte
{
    None = 0,
    Shift = 1,
    Ctrl = 2,
}

public readonly record struct DragBox(ScreenPoint Start, ScreenPoint End)
{
    public bool Contains(ScreenPoint point) =>
        point.X >= MathF.Min(Start.X, End.X) && point.X <= MathF.Max(Start.X, End.X)
        && point.Y >= MathF.Min(Start.Y, End.Y) && point.Y <= MathF.Max(Start.Y, End.Y);

    public bool Exceeds(float pixels) => MathF.Abs(End.X - Start.X) >= pixels || MathF.Abs(End.Y - Start.Y) >= pixels;
}

/// <summary>
/// COMMAND_CONTRACT.md as a state machine: which mode is armed, what is selected, and what each click or action does.
/// It knows nothing about the engine. Commands go to the session, and what to show comes out of <see cref="DrainFeedback"/>.
/// Clicks on HUD panels must not be passed in; only the world and the minimap are confirm surfaces.
/// </summary>
public sealed class InputController
{
    public const float BoxSelectPixels = 6f;
    public const float BoxDrawPixels = 8f;

    private readonly MatchSession _session;
    private readonly World _world;
    private readonly IBattleView _view;
    private readonly Picker _picker;
    private readonly OrderIssuer _orders;
    private readonly List<InputFeedback> _feedback = new();
    private DragBox? _drag;
    private int _rallyBuilding;

    public InputController(MatchSession session, IBattleView view)
    {
        _session = session;
        _world = session.Simulation.World;
        _view = view;
        _picker = new Picker(session.Simulation, session.LocalPlayer, view);
        Selection = new Selection(session.Simulation);
        _orders = new OrderIssuer(session, Selection, _picker);
        session.AfterTick += _ => DropDead();
    }

    /// <summary>The host starts a new match; this controller belongs to the old one.</summary>
    public event Action? RestartRequested;

    public Selection Selection { get; }
    public ArmedMode Armed { get; private set; }

    /// <summary>The building being placed while <see cref="Armed"/> is Build.</summary>
    public string? BuildTypeId { get; private set; }
    public bool PauseOverlayOpen { get; private set; }
    public bool HelpOverlayOpen { get; private set; }

    public bool Dragging => _drag != null;

    /// <summary>The selection box to draw, or null while the drag is too small to show.</summary>
    public DragBox? VisibleDrag => _drag is DragBox drag && drag.Exceeds(BoxDrawPixels) ? drag : null;

    public bool OverlayOpen => PauseOverlayOpen || HelpOverlayOpen;

    public IReadOnlyList<InputFeedback> DrainFeedback()
    {
        InputFeedback[] drained = _feedback.ToArray();
        _feedback.Clear();
        return drained;
    }

    public void Perform(GameAction action)
    {
        if (OverlayOpen && action is not GameAction.Escape && !(HelpOverlayOpen && action is GameAction.ToggleHelp))
        {
            return;
        }

        switch (action)
        {
            case GameAction.ArmMove:
                ArmForUnits(ArmedMode.Move);
                break;
            case GameAction.ArmAttack:
                ArmForUnits(ArmedMode.Attack);
                break;
            case GameAction.ArmPatrol:
                ArmForUnits(ArmedMode.Patrol);
                break;
            case GameAction.ArmRally:
                ArmRally();
                break;
            case GameAction.ArmBuild build:
                ArmBuild(build.TypeId);
                break;
            case GameAction.TogglePause:
                _session.Paused = !_session.Paused;
                break;
            case GameAction.Slower:
                _session.ChangeSpeed(-1);
                break;
            case GameAction.Faster:
                _session.ChangeSpeed(1);
                break;
            case GameAction.Restart:
                RestartRequested?.Invoke();
                break;
            case GameAction.ToggleHelp:
                HelpOverlayOpen = !HelpOverlayOpen;
                _drag = null;
                break;
            case GameAction.Escape:
                Escape();
                break;
            default:
                Report(_orders.Immediate(action));
                break;
        }
    }

    /// <summary>A roster click: keeps just this one of the selection.</summary>
    public void SelectOnly(int id)
    {
        if (!OverlayOpen && Selection.Contains(id))
        {
            Selection.Replace(new[] { id });
            DropDead();
            _feedback.Add(new InputFeedback(FeedbackKind.SelectionChanged));
        }
    }

    /// <summary>For the menu button. The Escape key reaches the same overlay only after cancelling everything else.</summary>
    public void OpenPauseOverlay()
    {
        HelpOverlayOpen = false;
        PauseOverlayOpen = true;
        _drag = null;
    }

    public void LeftPress(ScreenPoint at, Modifiers modifiers = Modifiers.None)
    {
        if (OverlayOpen)
        {
            return;
        }

        if (Armed != ArmedMode.None)
        {
            ConfirmArmed(_view.ToWorld(at), at, modifiers);
            return;
        }

        _drag = new DragBox(at, at);
    }

    public void PointerMove(ScreenPoint at)
    {
        if (_drag is DragBox drag)
        {
            _drag = drag with { End = at };
        }
    }

    public void LeftRelease(ScreenPoint at, Modifiers modifiers = Modifiers.None)
    {
        if (_drag is not DragBox started)
        {
            return;
        }

        _drag = null;
        DragBox drag = started with { End = at };
        bool additive = modifiers.HasFlag(Modifiers.Shift);
        if (drag.Exceeds(BoxSelectPixels))
        {
            SelectBox(drag, additive);
        }
        else
        {
            SelectAt(_view.ToWorld(at), at, additive);
        }
    }

    public void RightPress(ScreenPoint at, Modifiers modifiers = Modifiers.None)
    {
        if (!OverlayOpen)
        {
            Command(_view.ToWorld(at), at, modifiers);
        }
    }

    /// <summary>A minimap left press or drag: confirms an armed command, otherwise moves the camera.</summary>
    public void MinimapLeft(WorldPoint at, Modifiers modifiers = Modifiers.None)
    {
        if (OverlayOpen)
        {
            return;
        }

        if (Armed != ArmedMode.None)
        {
            ConfirmArmed(at, null, modifiers);
            return;
        }

        _feedback.Add(new InputFeedback(FeedbackKind.CentreCamera, At: at, OnMinimap: true));
    }

    public void MinimapRight(WorldPoint at, Modifiers modifiers = Modifiers.None)
    {
        if (!OverlayOpen)
        {
            Command(at, null, modifiers);
        }
    }

    /// <summary>The first tile of the building being placed: the tile under the pointer.</summary>
    public static (int X, int Y) BuildTile(WorldPoint at) => (at.X.FloorToInt(), at.Y.FloorToInt());

    private void Escape()
    {
        if (PauseOverlayOpen)
        {
            PauseOverlayOpen = false;
        }
        else if (HelpOverlayOpen)
        {
            HelpOverlayOpen = false;
        }
        else if (Armed != ArmedMode.None)
        {
            Disarm();
            _feedback.Add(new InputFeedback(FeedbackKind.ArmCancelled));
        }
        else if (!Selection.IsEmpty)
        {
            Selection.Clear();
            _feedback.Add(new InputFeedback(FeedbackKind.SelectionChanged));
        }
        else
        {
            PauseOverlayOpen = true;
        }

        _drag = null;
    }

    private void ArmForUnits(ArmedMode mode)
    {
        if (Selection.Units().Count == 0)
        {
            Reject(InputNotice.SelectUnitsFirst);
            return;
        }

        Arm(mode);
    }

    private void ArmRally()
    {
        if (Selection.FirstBuilding((_, def) => def.SupportsRally) is not int building)
        {
            Reject(InputNotice.SelectRallyBuilding);
            return;
        }

        Arm(ArmedMode.Rally);
        _rallyBuilding = building;
    }

    private void ArmBuild(string typeId)
    {
        if (Selection.IsEmpty)
        {
            Reject(InputNotice.SelectUnitsFirst);
            return;
        }

        Arm(ArmedMode.Build);
        BuildTypeId = typeId;
    }

    private void Arm(ArmedMode mode)
    {
        Disarm();
        _drag = null;
        Armed = mode;
        _feedback.Add(new InputFeedback(FeedbackKind.Armed));
    }

    private void Disarm()
    {
        Armed = ArmedMode.None;
        BuildTypeId = null;
        _rallyBuilding = 0;
    }

    /// <summary>A click without a screen point came from the minimap.</summary>
    private void Command(WorldPoint at, ScreenPoint? screen, Modifiers modifiers)
    {
        if (Armed != ArmedMode.None)
        {
            ConfirmArmed(at, screen, modifiers);
        }
        else if (Selection.Units().Count > 0)
        {
            Report(InMap(at) ? _orders.Context(at, screen, modifiers) : Refusal(InputNotice.OutsideMap), at, screen == null);
        }
    }

    /// <summary>A refused confirm leaves the mode armed and the selection as it was.</summary>
    private void ConfirmArmed(WorldPoint at, ScreenPoint? screen, Modifiers modifiers)
    {
        bool onMinimap = screen == null;
        bool queued = modifiers.HasFlag(Modifiers.Shift);
        InputFeedback outcome;
        if (Armed == ArmedMode.Build && onMinimap)
        {
            outcome = Refusal(InputNotice.PlaceBuildInMainView);
        }
        else if (!InMap(at))
        {
            outcome = Refusal(InputNotice.OutsideMap);
        }
        else
        {
            outcome = Armed switch
            {
                ArmedMode.Move => _orders.Move(at, queued),
                ArmedMode.Attack => _orders.AttackOrAttackMove(at, screen, queued),
                ArmedMode.Patrol => _orders.Patrol(at, queued),
                ArmedMode.Rally => _orders.Rally(_rallyBuilding, at),
                ArmedMode.Build => _orders.Build(BuildTypeId!, BuildTile(at)),
                _ => throw new InvalidOperationException($"Cannot confirm {Armed}."),
            };
        }

        if (outcome.Kind != FeedbackKind.Rejected)
        {
            Disarm();
        }

        Report(outcome, at, onMinimap);
    }

    private void SelectAt(WorldPoint at, ScreenPoint screen, bool additive)
    {
        int? hit = _picker.EntityAt(at, screen, ownOnly: true);
        if (additive)
        {
            if (hit is int toggled)
            {
                Selection.Toggle(toggled);
            }
        }
        else
        {
            Selection.Replace(hit is int single ? new[] { single } : Array.Empty<int>());
        }

        _feedback.Add(new InputFeedback(FeedbackKind.SelectionChanged, At: at));
    }

    /// <summary>Units win over buildings, so dragging over an army in the base does not pick up the base.</summary>
    private void SelectBox(DragBox box, bool additive)
    {
        var units = new List<int>();
        var buildings = new List<int>();
        foreach (int id in _world.Tags)
        {
            if (_picker.IsOwn(id) && _world.IsAttackable(id) && box.Contains(_view.ToScreen(_world.Positions.Get(id))))
            {
                (_world.Footprints.Has(id) ? buildings : units).Add(id);
            }
        }

        List<int> found = units.Count > 0 ? units : buildings;
        if (additive)
        {
            Selection.Add(found);
        }
        else
        {
            Selection.Replace(found);
        }

        _feedback.Add(new InputFeedback(FeedbackKind.SelectionChanged));
    }

    /// <summary>Losing the last unit, or the building being rallied, also ends the mode that needed it.</summary>
    private void DropDead()
    {
        Selection.DropDead();
        bool lost = Armed switch
        {
            ArmedMode.None => false,
            ArmedMode.Rally => !Selection.Contains(_rallyBuilding),
            ArmedMode.Build => Selection.IsEmpty,
            _ => Selection.Units().Count == 0,
        };
        if (lost)
        {
            Disarm();
            _feedback.Add(new InputFeedback(FeedbackKind.ArmCancelled));
        }
    }

    private bool InMap(WorldPoint at) => _world.Map.InBounds(at.X.FloorToInt(), at.Y.FloorToInt());

    private void Reject(InputNotice notice) => _feedback.Add(Refusal(notice));

    private void Report(InputFeedback outcome, WorldPoint? at = null, bool onMinimap = false) =>
        _feedback.Add(outcome with { At = at, OnMinimap = onMinimap });

    private static InputFeedback Refusal(InputNotice notice) => new(FeedbackKind.Rejected, notice);
}
