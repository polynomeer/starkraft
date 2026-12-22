using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>
/// The whole map in the same diamond shape as the main view, so up on one is up on the other. A left click moves the
/// camera or confirms an armed command, a right click commands.
/// </summary>
public partial class Minimap : Control
{
    private MatchSession _session = null!;
    private World _world = null!;
    private WorldView _view = null!;
    private InputController _input = null!;
    private CameraRig _camera = null!;
    private Picker _picker = null!;
    private ImageTexture _terrain = null!;
    private bool _panning;

    public void Build(MatchSession session, WorldView view, InputController input, CameraRig camera)
    {
        _session = session;
        _world = session.Simulation.World;
        _view = view;
        _input = input;
        _camera = camera;
        _picker = new Picker(session.Simulation, session.LocalPlayer);
        _terrain = PaintTerrain(_world.Map);
    }

    public bool HasPointer(Vector2 screen) => GetGlobalRect().HasPoint(screen);

    /// <summary>A place in the world to a point in this control.</summary>
    public Vector2 ToLocal(Vector2 world) => Origin + Iso.ToCanvas(world.X, world.Y) * Shrink;

    public WorldPoint ToWorld(Vector2 local)
    {
        Vector2 world = Iso.ToWorld((local - Origin) / Shrink);
        return WorldPoint.FromFloat(world.X, world.Y);
    }

    private Vector2 MapSize => new(_world.Map.Width, _world.Map.Height);

    /// <summary>Fits the diamond, which is as wide and as tall as both sides of the map together.</summary>
    private float Shrink
    {
        get
        {
            float sides = MapSize.X + MapSize.Y;
            return Mathf.Min(Size.X / (sides * Iso.TileWidth / 2f), Size.Y / (sides * Iso.TileHeight / 2f));
        }
    }

    /// <summary>Where the map's (0,0) corner goes so the diamond is centred.</summary>
    private Vector2 Origin
    {
        get
        {
            Vector2 size = MapSize;
            Vector2 centre = Iso.ToCanvas(size.X / 2f, size.Y / 2f);
            float middleX = (Iso.ToCanvas(size.X, 0).X + Iso.ToCanvas(0, size.Y).X) / 2f;
            return Size / 2f - new Vector2(middleX, centre.Y) * Shrink;
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                _panning = _input.Armed == ArmedMode.None;
                _input.MinimapLeft(ToWorld(press.Position), Main.ModifiersOf(press));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left }:
                _panning = false;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } press:
                _input.MinimapRight(ToWorld(press.Position), Main.ModifiersOf(press));
                break;
            case InputEventMouseMotion motion when _panning:
                _input.MinimapLeft(ToWorld(motion.Position));
                break;
        }

        AcceptEvent();
    }

    public override void _Draw()
    {
        float shrink = Shrink;
        DrawSetTransformMatrix(new Transform2D(Iso.ToCanvas(1, 0) * shrink, Iso.ToCanvas(0, 1) * shrink, Origin));
        DrawTextureRect(_terrain, new Rect2(Vector2.Zero, MapSize), false);
        DrawSetTransformMatrix(Transform2D.Identity);
        foreach (int id in _world.Tags)
        {
            bool resource = _world.ResourceNodes.Has(id);
            bool own = _picker.IsOwn(id);
            if (resource || own || _picker.IsVisible(id))
            {
                float size = _world.Footprints.Has(id) ? 7f : resource ? 4f : 3f;
                Color color = resource ? new Color("9fe3d0") : own ? HudTheme.GoldBright : HudTheme.Bad;
                Position at = _world.Positions.Get(id);
                Vector2 centre = ToLocal(new Vector2(at.X.Raw, at.Y.Raw) / Fix.OneRaw);
                DrawRect(new Rect2(centre - new Vector2(size, size) / 2f, new Vector2(size, size)), color);
            }
        }

        Rect2 seen = _camera.VisibleCanvas();
        Vector2 corner = Origin + (seen.Position - _view.CanvasOrigin) * shrink;
        Rect2 frame = new Rect2(corner, seen.Size * shrink).Intersection(new Rect2(Vector2.Zero, Size));
        DrawRect(frame, HudTheme.Paper, false, 1.5f);
    }

    private static ImageTexture PaintTerrain(MapGrid map)
    {
        var image = Image.CreateEmpty(map.Width, map.Height, false, Image.Format.Rgb8);
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                image.SetPixel(x, y, map.IsBlocked(x, y) ? new Color("3b382f") : new Color("66753e"));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }
}
