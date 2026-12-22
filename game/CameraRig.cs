using Godot;

namespace Samjae.Client;

/// <summary>Camera movement from docs/input-mapping-spec.md. Its centre never leaves the map.</summary>
public partial class CameraRig : Camera2D
{
    public const float DefaultZoom = 0.75f;
    private const float MinZoom = 0.35f;
    private const float MaxZoom = 1.6f;
    private const float PanSpeed = 900f;
    private const float EdgePixels = 20f;

    private bool _edgesArmed;

    private WorldView _view = null!;
    private Vector2 _mapSize;

    public void Build(WorldView view, int mapWidth, int mapHeight)
    {
        _view = view;
        _mapSize = new Vector2(mapWidth, mapHeight);
        SetZoom(DefaultZoom);
    }

    /// <summary>The view centre sits in the middle of the space the HUD leaves free.</summary>
    public void SetZoom(float zoom)
    {
        Zoom = new Vector2(zoom, zoom);
        Offset = new Vector2(0f, (Hud.BottomHeight - Hud.TopHeight) / 2f / zoom);
    }

    /// <summary>The part of the canvas between the HUD bars.</summary>
    public Rect2 VisibleCanvas()
    {
        Vector2 screen = GetViewportRect().Size;
        Transform2D toCanvas = GetViewport().CanvasTransform.AffineInverse();
        return toCanvas * new Rect2(0f, Hud.TopHeight, screen.X, screen.Y - Hud.TopHeight - Hud.BottomHeight);
    }

    public void CentreOn(Vector2 world)
    {
        world = world.Clamp(Vector2.Zero, _mapSize);
        Position = _view.WorldToCanvas(world.X, world.Y);
        ForceUpdateScroll();
    }

    /// <summary>Moves by screen pixels, so the speed looks the same at any zoom.</summary>
    public void PanBy(Vector2 screen) => CentreOn(_view.CanvasToWorld(Position + screen / Zoom.X));

    public void PanFromKeysAndEdges(float delta, Vector2? pointer, Vector2 screenSize)
    {
        Vector2 direction = Vector2.Zero;
        direction.X = Godot.Input.GetAxis("ui_left", "ui_right");
        direction.Y = Godot.Input.GetAxis("ui_up", "ui_down");
        if (EdgePanFrom(pointer, screenSize) is Vector2 at)
        {
            direction.X += at.X < EdgePixels ? -1f : at.X > screenSize.X - EdgePixels ? 1f : 0f;
            direction.Y += at.Y < EdgePixels ? -1f : at.Y > screenSize.Y - EdgePixels ? 1f : 0f;
        }

        if (direction != Vector2.Zero)
        {
            PanBy(direction.Clamp(-Vector2.One, Vector2.One) * PanSpeed * delta);
        }
    }

    /// <summary>
    /// Edges work only once the pointer has been inside since it entered the window. Otherwise a pointer that happens to
    /// rest at the border when the game opens would drag the camera away.
    /// </summary>
    private Vector2? EdgePanFrom(Vector2? pointer, Vector2 screenSize)
    {
        if (pointer is not Vector2 at)
        {
            _edgesArmed = false;
            return null;
        }

        _edgesArmed |= new Rect2(Vector2.Zero, screenSize).Grow(-EdgePixels * 2f).HasPoint(at);
        return _edgesArmed ? at : null;
    }

    /// <summary>Keeps the point under the pointer still.</summary>
    public void ZoomBy(float factor, Vector2 pointerCanvas)
    {
        float zoom = Mathf.Clamp(Zoom.X * factor, MinZoom, MaxZoom);
        Vector2 moved = pointerCanvas + (Position - pointerCanvas) * (Zoom.X / zoom);
        SetZoom(zoom);
        CentreOn(_view.CanvasToWorld(moved));
    }
}
