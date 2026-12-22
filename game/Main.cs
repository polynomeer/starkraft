using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using Samjae.Bots;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>
/// Wires the engine to the match: events in, drawing out. Flags after "--":
///   --seed N  --input-test  --shot FILE.png --shot-after SECONDS
///   --bench SECONDS --units N --bench-cam crowd|map --out FILE.json
/// </summary>
public partial class Main : Node2D, IBattleView
{
    private const int LocalPlayer = 1;
    private const string ContentRoot = "res://../content/";

    private Dictionary<string, string> _flags = new();
    private Hotkeys _hotkeys = null!;
    private Hud _hud = null!;
    private GroundMarkers _markers = null!;
    private Benchmark? _benchmark;
    private Vector2? _pointer;
    private bool _middlePan;
    private double _shotAfter = double.PositiveInfinity;

    public MatchSession Session { get; private set; } = null!;
    public InputController Input { get; private set; } = null!;
    public WorldView World { get; private set; } = null!;
    public CameraRig Camera { get; private set; } = null!;

    public override void _Ready()
    {
        _flags = ParseFlags(OS.GetCmdlineUserArgs());
        GameContent content = LoadContent();
        bool bench = _flags.ContainsKey("bench");
        Session = bench ? BenchmarkMatch.Start(content, IntFlag("units", 200)) : StartMatch(content);
        _hotkeys = new Hotkeys(content);

        World = new WorldView();
        AddChild(World);
        World.Build(Session, new Art(), revealAll: bench);
        Camera = new CameraRig();
        AddChild(Camera);
        Camera.Build(World, Session.Simulation.World.Map.Width, Session.Simulation.World.Map.Height);
        Camera.MakeCurrent();
        CentreOnOwnBase();

        Input = new InputController(Session, this);
        _markers = new GroundMarkers();
        World.AddChild(_markers);
        _markers.Build(World, Input.Selection, Session.Simulation.World);
        var bars = new HealthBars();
        World.AddChild(bars);
        bars.Build(World, Input.Selection, Session.Simulation.World);
        _hud = new Hud();
        AddChild(_hud);
        _hud.Build(Session, Input);

        if (_flags.ContainsKey("shot") && !bench)
        {
            _shotAfter = double.Parse(_flags.GetValueOrDefault("shot-after", "1"), CultureInfo.InvariantCulture);
        }

        if (bench)
        {
            _benchmark = new Benchmark(this, _flags);
        }

        if (_flags.ContainsKey("input-test"))
        {
            CallDeferred(MethodName.RunInputTest);
        }
    }

    public override void _Process(double delta)
    {
        if (_flags.ContainsKey("input-test"))
        {
            return;
        }

        _benchmark?.BeginFrame();
        Session.Advance(delta);
        World.Interpolate(Session.TickFraction);
        if (_benchmark == null && !Input.OverlayOpen)
        {
            bool edgesActive = !Input.Dragging && !_middlePan && GetWindow().HasFocus() && !_flags.ContainsKey("shot");
            Camera.PanFromKeysAndEdges((float)delta, edgesActive ? _pointer : null, GetViewportRect().Size);
        }

        ShowFeedback();
        _benchmark?.EndFrame(delta);
        _shotAfter -= delta;
        if (_shotAfter <= 0)
        {
            SaveScreenshot(_flags["shot"]);
            GetTree().Quit();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMMouseExit)
        {
            _pointer = null;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton button:
                HandleButton(button);
                break;
            case InputEventMouseMotion motion:
                HandleMotion(motion);
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                HandleKey(key);
                break;
        }
    }

    public WorldPoint ToWorld(ScreenPoint screen)
    {
        Vector2 world = World.CanvasToWorld(ScreenToCanvas(new Vector2(screen.X, screen.Y)));
        return WorldPoint.FromFloat(world.X, world.Y);
    }

    public ScreenPoint ToScreen(Position world) => ToPoint(GetViewport().CanvasTransform * World.WorldToCanvas(world));

    public bool CoversBody(int entity, ScreenPoint at) =>
        World.NodeOf(entity) is EntityNode node && node.Covers(ScreenToCanvas(new Vector2(at.X, at.Y)));

    public void SaveScreenshot(string path) => GetViewport().GetTexture().GetImage().SavePng(path);

    private static ScreenPoint ToPoint(Vector2 screen) => new(screen.X, screen.Y);

    private Vector2 ScreenToCanvas(Vector2 screen) => GetViewport().CanvasTransform.AffineInverse() * screen;

    private void HandleButton(InputEventMouseButton button)
    {
        ScreenPoint at = ToPoint(button.Position);
        Modifiers modifiers = (button.ShiftPressed ? Modifiers.Shift : 0) | (button.CtrlPressed ? Modifiers.Ctrl : 0);
        switch (button.ButtonIndex)
        {
            case MouseButton.Left when button.Pressed:
                Input.LeftPress(at, modifiers);
                break;
            case MouseButton.Left:
                Input.LeftRelease(at, modifiers);
                break;
            case MouseButton.Right when button.Pressed:
                Input.RightPress(at, modifiers);
                break;
            case MouseButton.Middle:
                _middlePan = button.Pressed && !Input.OverlayOpen;
                break;
            case MouseButton.WheelUp when button.Pressed:
                ZoomBy(1.1f, button.Position);
                break;
            case MouseButton.WheelDown when button.Pressed:
                ZoomBy(1f / 1.1f, button.Position);
                break;
        }
    }

    private void HandleMotion(InputEventMouseMotion motion)
    {
        _pointer = motion.Position;
        Input.PointerMove(ToPoint(motion.Position));
        if (_middlePan && !Input.OverlayOpen)
        {
            Camera.PanBy(-motion.Relative);
        }
    }

    /// <summary>Uses the key's place on the keyboard, so shortcuts work while the Korean input method is on.</summary>
    private void HandleKey(InputEventKey key)
    {
        string name = OS.GetKeycodeString(key.PhysicalKeycode);
        if (_hotkeys.ActionFor(name) is GameAction action)
        {
            Input.Perform(action);
        }
        else if (!Input.OverlayOpen)
        {
            HandleCameraKey(key.PhysicalKeycode);
        }
    }

    private void HandleCameraKey(Key key)
    {
        Vector2 centre = GetViewportRect().Size / 2f;
        switch (key)
        {
            case Key.Key0:
                Camera.Zoom = new Vector2(CameraRig.DefaultZoom, CameraRig.DefaultZoom);
                CentreOnOwnBase();
                break;
            case Key.Home when !Input.Selection.IsEmpty:
                Camera.CentreOn(Centroid(Input.Selection.Ids));
                break;
            case Key.End:
                CentreOnOwnBase();
                break;
            case Key.Equal:
                ZoomBy(1.1f, centre);
                break;
            case Key.Minus:
                ZoomBy(1f / 1.1f, centre);
                break;
        }
    }

    private void ZoomBy(float factor, Vector2 screen)
    {
        if (!Input.OverlayOpen)
        {
            Camera.ZoomBy(factor, ScreenToCanvas(screen));
        }
    }

    /// <summary>The average place of what the local player owns.</summary>
    private void CentreOnOwnBase()
    {
        World world = Session.Simulation.World;
        var own = new List<int>();
        foreach (int id in world.Tags)
        {
            if (world.Tags.Get(id).Faction == LocalPlayer)
            {
                own.Add(id);
            }
        }

        if (own.Count > 0)
        {
            Camera.CentreOn(Centroid(own));
        }
    }

    private Vector2 Centroid(IReadOnlyCollection<int> ids)
    {
        Vector2 sum = Vector2.Zero;
        foreach (int id in ids)
        {
            Position at = Session.Simulation.World.Positions.Get(id);
            sum += new Vector2(at.X.Raw, at.Y.Raw) / Fix.OneRaw;
        }

        return sum / ids.Count;
    }

    private void ShowFeedback()
    {
        foreach (InputFeedback feedback in Input.DrainFeedback())
        {
            if (feedback.Notice != InputNotice.None)
            {
                _hud.ShowNotice(Texts.Of(feedback.Notice));
            }

            bool marksGround = feedback.Kind is not (FeedbackKind.SelectionChanged or FeedbackKind.Armed or FeedbackKind.ArmCancelled);
            if (marksGround && feedback.At is WorldPoint at)
            {
                _markers.Ping(World.WorldToCanvas(new Position(at.X, at.Y)), feedback.Kind);
            }
        }
    }

    private MatchSession StartMatch(GameContent content) =>
        new(Scenario.Standard((ulong)IntFlag("seed", 1)), content, LocalPlayer, new SimpleBot(2, BotStyle.Gunners));

    private static GameContent LoadContent()
    {
        static string Read(string name) => File.ReadAllText(ProjectSettings.GlobalizePath(ContentRoot + name));
        return ContentParser.Parse(Read("units.json"), Read("weapons.json"), Read("buildings.json"), Read("techs.json"));
    }

    private async void RunInputTest()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int failures = new InputTest(this).Run();
        if (_flags.TryGetValue("shot", out string? shot))
        {
            ShowFeedback();
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveScreenshot(shot);
        }

        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    private int IntFlag(string name, int fallback) =>
        _flags.TryGetValue(name, out string? text) ? int.Parse(text, CultureInfo.InvariantCulture) : fallback;

    private static Dictionary<string, string> ParseFlags(string[] args)
    {
        var flags = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                bool hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
                flags[args[i][2..]] = hasValue ? args[++i] : "";
            }
        }

        return flags;
    }
}
