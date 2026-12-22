using Godot;
using Samjae.Core;

namespace Samjae.Client;

/// <summary>One drawn unit, building or resource. Its position is where it stands on the ground, which is also what y-sorting uses.</summary>
public partial class EntityNode : Node2D
{
    private const float UnitScale = 0.3f;
    private const float UnitClickHalfWidth = 22f;
    private const float UnitClickHeight = 62f;
    private const float UnitClickBelowFeet = 8f;

    private Sprite? _sprite;
    private Sprite2D? _body;
    private Vector2 _previous;
    private Vector2 _next;

    public bool IsBuilding { get; private set; }

    public static EntityNode ForUnit(Sprite sprite, Color tint)
    {
        var node = new EntityNode();
        node.AddBody(sprite, UnitScale, 0f, tint);
        return node;
    }

    /// <summary>Stands on the footprint's centre, so units on any side of it sort correctly. The art reaches down to the front corner.</summary>
    public static EntityNode ForBuilding(Sprite sprite, BuildingFootprint footprint, Color tint)
    {
        var node = new EntityNode { IsBuilding = true };
        int tiles = footprint.Width + footprint.Height;
        float scale = tiles * Iso.TileWidth / 2f / sprite.Texture.GetWidth();
        node.AddBody(sprite, scale, tiles * Iso.TileHeight / 4f, tint);
        return node;
    }

    public static EntityNode ForResource(ResourceKind kind)
    {
        var node = new EntityNode();
        Color color = kind == ResourceKind.Gas ? new Color("5fb8a8") : new Color("c9a04a");
        foreach ((float x, float y, float size) in new[] { (-16f, -4f, 20f), (12f, -8f, 24f), (0f, 6f, 16f) })
        {
            node.AddChild(new Polygon2D
            {
                Color = color.Darkened(0.02f * size - 0.3f),
                Polygon = new[] { new Vector2(x - size / 2, y), new Vector2(x, y - size * 1.5f), new Vector2(x + size / 2, y), new Vector2(x, y + size / 4) },
            });
        }

        return node;
    }

    public void PlaceAt(Vector2 canvas)
    {
        _previous = canvas;
        _next = canvas;
        Position = canvas;
    }

    public void MoveTo(Vector2 canvas)
    {
        _previous = _next;
        _next = canvas;
    }

    public void Interpolate(float fraction)
    {
        float deltaX = _next.X - _previous.X;
        if (_body != null && !IsBuilding && Mathf.Abs(deltaX) > 0.2f)
        {
            _body.FlipH = deltaX < 0f;
        }

        Position = _previous.Lerp(_next, fraction);
    }

    public void SetUnfinished(bool unfinished) => SelfModulateBody(unfinished ? 0.55f : 1f);

    /// <summary>Units use a generous box, because they are small and move. Buildings use the art's own outline.</summary>
    public bool Covers(Vector2 canvas)
    {
        if (_sprite == null || _body == null || !Visible)
        {
            return false;
        }

        Vector2 local = canvas - Position;
        if (!IsBuilding)
        {
            return Mathf.Abs(local.X) <= UnitClickHalfWidth && local.Y <= UnitClickBelowFeet && local.Y >= -UnitClickHeight;
        }

        Vector2 pixel = local / _body.Scale - _body.Offset;
        return _sprite.IsOpaque(Mathf.FloorToInt(pixel.X), Mathf.FloorToInt(pixel.Y));
    }

    private void SelfModulateBody(float alpha)
    {
        if (_body != null && !Mathf.IsEqualApprox(_body.SelfModulate.A, alpha))
        {
            _body.SelfModulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void AddBody(Sprite sprite, float scale, float drop, Color tint)
    {
        _sprite = sprite;
        _body = new Sprite2D
        {
            Texture = sprite.Texture,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            Centered = false,
            Scale = new Vector2(scale, scale),
            Offset = new Vector2(-sprite.Texture.GetWidth() / 2f, drop / scale - sprite.Texture.GetHeight()),
            Modulate = tint,
        };
        AddChild(_body);
    }
}
