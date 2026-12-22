using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>
/// Pushes real mouse and key events through the viewport and checks what the game made of them, at several zoom levels
/// and camera positions. Rules are tested in game.tests; this covers only the engine side.
/// </summary>
public sealed class InputTest
{
    private static readonly float[] Zooms = { 0.5f, 0.75f, 1f, 1.5f };

    private readonly Main _main;
    private readonly World _world;
    private readonly DeterministicRandom _seed = new(99);
    private int _failures;

    public InputTest(Main main)
    {
        _main = main;
        _world = main.Session.Simulation.World;
    }

    private InputController Input => _main.Input;
    private Hud Hud => _main.Hud;

    public int Run()
    {
        _main.Session.Advance(MatchSession.TickSeconds);
        _main.World.Interpolate(1f);
        Check("tile-lookup", TileLookup());
        Check("click-bodies", ClickBodies());
        Check("click-ground", ClickGround());
        Check("drag-box", DragBox());
        Check("keys", Keys());
        Input.Selection.Clear();
        Check("play", Play());
        // These leave training and orders behind, so they come after the scripted opening.
        Check("buttons", Buttons());
        Check("minimap", MinimapClicks());
        Check("hud-blocks", HudBlocks());
        Check("overlays", OverlayButtons());
        Check("result", ResultPage());
        GD.Print($"input-test failures={_failures}");
        return _failures;
    }

    /// <summary>Panels keep their size and stay on screen in every window shape and for every selection.</summary>
    public async Task RunLayout()
    {
        var outcomes = new List<bool>();
        Window window = _main.GetWindow();
        Vector2I original = window.Size;
        int[] own = OwnIds().ToArray();
        foreach (Vector2I size in new[] { new Vector2I(1024, 768), new Vector2I(1280, 720), new Vector2I(1920, 1080), new Vector2I(2560, 1080) })
        {
            window.Size = size;
            var shapes = new HashSet<string>();
            foreach (int[] ids in new[] { Array.Empty<int>(), own[..1], own[1..2], own })
            {
                Input.Selection.Replace(ids);
                Hud.Refresh();
                await Frames(3);
                Rect2 screen = _main.GetViewport().GetVisibleRect();
                Control[] panels = { Hud.Minimap, Hud.SelectionPanel, Hud.Commands };
                Rect2[] rects = panels.Select(panel => panel.GetGlobalRect()).ToArray();
                shapes.Add(string.Join(' ', rects));
                outcomes.Add(rects.All(rect => screen.GrowIndividual(-8f, 0f, -8f, 0f).Encloses(rect)));
                outcomes.Add(!rects[0].Intersects(rects[1]) && !rects[1].Intersects(rects[2]));
                outcomes.Add(Hud.BottomBar.Size.Y == Hud.BottomHeight && screen.Size.Y - Hud.BottomHeight >= screen.Size.Y * 0.66f);
            }

            outcomes.Add(shapes.Count == 1);
            foreach (Action toggle in new Action[] { Hud.OpenMenu, () => Input.Perform(new GameAction.ToggleHelp()) })
            {
                toggle();
                Hud.Refresh();
                await Frames(3);
                outcomes.Add(Hud.Overlays.CoversAndCentres(_main.GetViewport().GetVisibleRect()));
                Input.Perform(new GameAction.Escape());
                Hud.Refresh();
            }
        }

        window.Size = original;
        Input.Selection.Clear();
        await Frames(3);
        Check("layout", outcomes);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await _main.ToSignal(_main.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private void Check(string name, IEnumerable<bool> outcomes)
    {
        bool[] all = outcomes.ToArray();
        int failed = all.Count(ok => !ok);
        GD.Print($"{name} checked={all.Length} failures={failed}");
        _failures += failed + (all.Length == 0 ? 1 : 0);
    }

    /// <summary>Our projection against the engine's own tile lookup.</summary>
    private IEnumerable<bool> TileLookup()
    {
        DeterministicRandom random = _seed;
        for (int i = 0; i < 20000; i++)
        {
            (Vector2I tile, Vector2 at) = RandomSpot(ref random);
            yield return _main.World.Tiles.LocalToMap(_main.World.WorldToCanvas(at.X, at.Y)) == tile;
        }
    }

    private IEnumerable<bool> ClickBodies()
    {
        int[] own = OwnIds().ToArray();
        foreach (float zoom in Zooms)
        {
            for (int shift = 0; shift < 12; shift++)
            {
                foreach (int id in own)
                {
                    bool building = _world.Footprints.Has(id);
                    foreach (float up in building ? new[] { 0f, 40f, 80f } : new[] { 2f, 20f, 45f, 58f })
                    {
                        Vector2 point = _main.World.NodeOf(id)!.Position + new Vector2(0f, -up);
                        Aim(point, shift, zoom);
                        Click(ToScreen(point), MouseButton.Left);
                        yield return Input.Selection.Ids.Count == 1 && IsAcceptable(Input.Selection.Ids.First(), id, point);
                    }
                }
            }
        }
    }

    /// <summary>A unit drawn in front of the target may rightly take the click.</summary>
    private bool IsAcceptable(int picked, int target, Vector2 point) =>
        picked == target || (_main.World.NodeOf(picked)!.Covers(point) && !_world.Footprints.Has(picked));

    private IEnumerable<bool> ClickGround()
    {
        DeterministicRandom random = _seed;
        int unit = OwnIds().First(id => !_world.Footprints.Has(id));
        foreach (float zoom in Zooms)
        {
            for (int i = 0; i < 500; i++)
            {
                Input.Selection.Replace(new[] { unit });
                (Vector2I tile, Vector2 at) = RandomSpot(ref random);
                Vector2 canvas = _main.World.WorldToCanvas(at.X, at.Y);
                Aim(canvas, i, zoom);
                Press(Key.M);
                int before = _main.Session.Pending.Count;
                Click(ToScreen(canvas), i % 2 == 0 ? MouseButton.Left : MouseButton.Right);
                yield return _main.Session.Pending.Count == before + 1
                    && _main.Session.Pending[^1] is PlayerCommand.Move move
                    && new Vector2I(move.X.FloorToInt(), move.Y.FloorToInt()) == tile;
            }
        }
    }

    private IEnumerable<bool> DragBox()
    {
        int[] units = OwnIds().Where(id => !_world.Footprints.Has(id)).ToArray();
        Vector2[] feet = units.Select(id => _main.World.NodeOf(id)!.Position).ToArray();
        var from = new Vector2(feet.Min(p => p.X) - 10f, feet.Min(p => p.Y) - 10f);
        var to = new Vector2(feet.Max(p => p.X) + 10f, feet.Max(p => p.Y) + 10f);
        foreach (float zoom in new[] { 0.5f, 0.75f })
        {
            Aim((from + to) / 2f, 0, zoom);
            Input.Selection.Clear();
            Button(ToScreen(from), MouseButton.Left, true);
            _main.GetViewport().PushInput(new InputEventMouseMotion { Position = ToScreen(to), GlobalPosition = ToScreen(to) }, true);
            yield return Input.VisibleDrag != null;
            Button(ToScreen(to), MouseButton.Left, false);
            yield return Input.Selection.Ids.SequenceEqual(units);
        }
    }

    private IEnumerable<bool> Keys()
    {
        Input.Selection.Replace(OwnIds());
        foreach ((Key key, ArmedMode mode) in new[]
        {
            (Key.M, ArmedMode.Move), (Key.A, ArmedMode.Attack), (Key.P, ArmedMode.Patrol),
            (Key.S, ArmedMode.Rally), (Key.B, ArmedMode.Build), (Key.R, ArmedMode.Build), (Key.G, ArmedMode.Build),
        })
        {
            Press(key);
            yield return Input.Armed == mode;
            Press(Key.Escape);
            yield return Input.Armed == ArmedMode.None && !Input.Selection.IsEmpty;
        }

        Press(Key.F1);
        yield return Input.HelpOverlayOpen;
        Press(Key.F1);
        yield return !Input.HelpOverlayOpen;
        Press(Key.Space);
        yield return _main.Session.Paused;
        Press(Key.Space);
        yield return !_main.Session.Paused;
    }

    /// <summary>Every button against its key: the same orders, mode and match state must come out.</summary>
    private IEnumerable<bool> Buttons()
    {
        int[] units = OwnIds().Where(id => !_world.Footprints.Has(id)).ToArray();
        int hall = OwnIds().First(id => _world.Footprints.Has(id));
        foreach (int[] ids in new[] { units, new[] { hall } })
        {
            Input.Selection.Replace(ids);
            Hud.Refresh();
            PanelButton[] offered = new CommandPanel(_main.Session, Input, new Hotkeys(_main.Session.Simulation.Content))
                .Buttons().OfType<PanelButton>().ToArray();
            yield return offered.Length >= 7;
            foreach (PanelButton button in offered)
            {
                string clicked = OutcomeOf(() => ClickControl(Hud.Commands.ButtonFor(button.Action)!));
                string pressed = OutcomeOf(() => Press(OS.FindKeycodeFromString(button.Key!)));
                bool same = clicked == pressed && clicked != OutcomeOf(() => { });
                if (!same)
                {
                    GD.Print($"  {button.Action}: click {clicked} key {pressed}");
                }

                yield return same;
            }
        }
    }

    private string OutcomeOf(Action act)
    {
        int before = _main.Session.Pending.Count;
        Input.DrainFeedback();
        act();
        IEnumerable<string> orders = _main.Session.Pending.Skip(before).Select(command => JsonSerializer.Serialize(command, command.GetType()));
        string notices = string.Join(',', Input.DrainFeedback().Select(feedback => $"{feedback.Kind}/{feedback.Notice}"));
        string outcome = $"{Input.Armed} {Input.BuildTypeId} [{string.Join(' ', orders)}] {notices}";
        if (Input.Armed != ArmedMode.None)
        {
            Input.Perform(new GameAction.Escape());
        }

        Hud.Refresh();
        return outcome;
    }

    private IEnumerable<bool> MinimapClicks()
    {
        Minimap map = Hud.Minimap;
        DeterministicRandom random = _seed;
        int unit = OwnIds().First(id => !_world.Footprints.Has(id));
        for (int i = 0; i < 200; i++)
        {
            (Vector2I tile, Vector2 at) = RandomSpot(ref random);
            Vector2 screen = map.GetGlobalRect().Position + map.ToLocal(at);
            WorldPoint back = map.ToWorld(map.ToLocal(at));
            yield return map.HasPointer(screen) && new Vector2I(back.X.FloorToInt(), back.Y.FloorToInt()) == tile;

            Input.Selection.Replace(new[] { unit });
            int before = _main.Session.Pending.Count;
            Click(screen, MouseButton.Right);
            Press(Key.M);
            Click(screen, MouseButton.Left);
            yield return _main.Session.Pending.Count == before + 2
                && _main.Session.Pending[^1] is PlayerCommand.Move move
                && new Vector2I(move.X.FloorToInt(), move.Y.FloorToInt()) == tile;

            Input.DrainFeedback();
            Click(screen, MouseButton.Left);
            yield return _main.Session.Pending.Count == before + 2 && Input.Selection.Contains(unit)
                && Input.DrainFeedback().Any(feedback => feedback.Kind == FeedbackKind.CentreCamera);
        }
    }

    /// <summary>A click on a panel must not reach the map under it, but a box dragged from the map may end on one.</summary>
    private IEnumerable<bool> HudBlocks()
    {
        int unit = OwnIds().First(id => !_world.Footprints.Has(id));
        Input.Selection.Replace(new[] { unit });
        Hud.Refresh();
        int before = _main.Session.Pending.Count;
        Rect2 bar = Hud.BottomBar.GetGlobalRect();
        float zoom = _main.Camera.Zoom.X;
        for (float x = 4f; x < bar.Size.X; x += 23f)
        {
            foreach (float y in new[] { 4f, Hud.TopHeight - 4f, bar.Position.Y + 4f, bar.End.Y - 4f })
            {
                Click(new Vector2(x, y), MouseButton.Right);
                Click(new Vector2(x, y), MouseButton.WheelUp);
                yield return _main.Session.Pending.Count == before && _main.Camera.Zoom.X == zoom && !Input.Dragging;
            }
        }

        Vector2 middle = _main.GetViewportRect().Size / 2f;
        Button(middle, MouseButton.Left, true);
        Vector2 onPanel = Hud.SelectionPanel.GetGlobalRect().GetCenter();
        _main.GetViewport().PushInput(new InputEventMouseMotion { Position = onPanel, GlobalPosition = onPanel }, true);
        yield return Input.VisibleDrag != null;
        Button(onPanel, MouseButton.Left, false);
        yield return !Input.Dragging;

        int[] own = OwnIds().ToArray();
        Input.Selection.Replace(own);
        Hud.Refresh();
        ClickControl(Hud.SelectionPanel.FirstRosterSlot);
        yield return Input.Selection.Ids.SequenceEqual(own.Take(1));
    }

    private IEnumerable<bool> OverlayButtons()
    {
        Hud.OpenMenu();
        yield return Input.PauseOverlayOpen && Hud.Overlays.IsPauseShown;
        int before = _main.Session.Pending.Count;
        Input.Selection.Replace(OwnIds().Take(1));
        Click(_main.GetViewportRect().Size / 2f + new Vector2(400f, 0f), MouseButton.Right);
        Click(Hud.Minimap.GetGlobalRect().GetCenter(), MouseButton.Right);
        ClickControl(Hud.Commands);
        yield return _main.Session.Pending.Count == before && Input.PauseOverlayOpen;
        Press(Key.Escape);
        Hud.Refresh();
        yield return !Input.PauseOverlayOpen && !Hud.Overlays.IsPauseShown;
        Press(Key.Bracketright);
        yield return _main.Session.SpeedPercent == 150;
        Press(Key.Bracketleft);
        yield return _main.Session.SpeedPercent == 100;
    }

    /// <summary>Ends the match by force and looks for the result, which must not appear before.</summary>
    private IEnumerable<bool> ResultPage()
    {
        Hud.Refresh();
        yield return !Hud.Overlays.IsResultShown;
        foreach (int id in _world.Tags)
        {
            if (_world.Tags.Get(id).Faction != _main.Session.LocalPlayer && _world.Healths.TryGet(id, out Health health))
            {
                health.Hp = 0;
            }
        }

        RunSeconds(1);
        Hud.Refresh();
        yield return _world.MatchEnded && _world.WinnerFaction == _main.Session.LocalPlayer && Hud.Overlays.IsResultShown;
    }

    private void ClickControl(Control control) => Click(control.GetGlobalRect().GetCenter(), MouseButton.Left);

    public void Press(Key key)
    {
        foreach (bool pressed in new[] { true, false })
        {
            _main.GetViewport().PushInput(new InputEventKey { PhysicalKeycode = key, Pressed = pressed }, true);
        }
    }

    /// <summary>Plays the opening with nothing but clicks and keys: mine, train, build, then march on the enemy.</summary>
    private IEnumerable<bool> Play()
    {
        // The clicks above left orders behind; let them run out so this starts from idle units.
        RunSeconds(1);
        ResourceStockpile stock = _world.Stockpile(_main.Session.LocalPlayer);
        int[] workers = OwnUnits("artisan");
        int hall = OwnIds().First(id => _world.Footprints.Has(id));
        int node = _world.ResourceNodes.GetEnumerator() is var nodes && nodes.MoveNext() ? nodes.Current : 0;

        foreach (int worker in workers)
        {
            ClickOn(worker, MouseButton.Left);
            ClickOn(node, MouseButton.Right);
        }

        int before = stock.Ore;
        RunSeconds(20);
        yield return stock.Ore > before;

        ClickOn(hall, MouseButton.Left);
        yield return Input.Selection.Contains(hall);
        for (int i = 0; i < 3; i++)
        {
            Press(Key.I);
        }

        RunSeconds(8);
        yield return OwnUnits("gunner").Length == 3;

        int cost = _main.Session.Simulation.Content.BuildingOrNull("granary")!.OreCost;
        for (int waited = 0; stock.Ore < cost && waited < 120; waited++)
        {
            RunSeconds(1);
        }

        ClickOn(workers[0], MouseButton.Left);
        Press(Key.R);
        ClickTile(new Vector2(4.5f, 20.5f), MouseButton.Left);
        RunSeconds(1);
        yield return OwnIds().Any(id => _world.Tags.Get(id).TypeId == "granary");

        int[] gunners = OwnUnits("gunner");
        Vector2 start = CanvasOf(gunners[0]);
        Input.Selection.Replace(gunners);
        Press(Key.A);
        ClickTile(new Vector2(30.5f, 15.5f), MouseButton.Left);
        RunSeconds(3);
        yield return CanvasOf(gunners[0]).X > start.X + 100f;
        _main.Camera.SetZoom(CameraRig.DefaultZoom);
        _main.Camera.CentreOn(new Vector2(10f, 16f));
    }

    private int[] OwnUnits(string type) => OwnIds().Where(id => _world.Tags.Get(id).TypeId == type).ToArray();

    private Vector2 CanvasOf(int id) => _main.World.WorldToCanvas(_world.Positions.Get(id));

    private void RunSeconds(int seconds)
    {
        for (int i = 0; i < seconds * Simulation.TicksPerSecond; i++)
        {
            _main.Session.Advance(MatchSession.TickSeconds);
        }

        _main.World.Interpolate(1f);
    }

    private void ClickOn(int entity, MouseButton button) => ClickCanvas(_main.World.NodeOf(entity)!.Position + new Vector2(0f, -8f), button);

    private void ClickTile(Vector2 world, MouseButton button) => ClickCanvas(_main.World.WorldToCanvas(world.X, world.Y), button);

    private void ClickCanvas(Vector2 canvas, MouseButton button)
    {
        Aim(canvas, 3, CameraRig.DefaultZoom);
        Click(ToScreen(canvas), button);
    }

    private IEnumerable<int> OwnIds()
    {
        var own = new List<int>();
        foreach (int id in _world.Tags)
        {
            if (_world.Tags.Get(id).Faction == _main.Session.LocalPlayer)
            {
                own.Add(id);
            }
        }

        return own;
    }

    /// <summary>Keeps off tile edges, where either tile is a right answer within float precision.</summary>
    private (Vector2I Tile, Vector2 At) RandomSpot(ref DeterministicRandom random)
    {
        var tile = new Vector2I(random.NextInt(_world.Map.Width), random.NextInt(_world.Map.Height));
        return (tile, tile + new Vector2(50 + random.NextInt(900), 50 + random.NextInt(900)) / 1000f);
    }

    private void Aim(Vector2 canvas, int variation, float zoom)
    {
        _main.Camera.SetZoom(zoom);
        _main.Camera.Position = canvas + new Vector2(variation % 7 * 11f, variation % 5 * -13f);
        _main.Camera.ForceUpdateScroll();
    }

    private Vector2 ToScreen(Vector2 canvas) => _main.GetViewport().CanvasTransform * canvas;

    private void Click(Vector2 screen, MouseButton button)
    {
        Button(screen, button, true);
        Button(screen, button, false);
    }

    private void Button(Vector2 screen, MouseButton button, bool pressed) =>
        _main.GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = screen, GlobalPosition = screen }, true);
}
