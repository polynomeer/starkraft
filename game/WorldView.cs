using System.Collections.Generic;
using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>Draws the match and moves it smoothly between ticks. It only reads from the core.</summary>
public partial class WorldView : Node2D
{
    private static readonly Color EnemyTint = new(1f, 0.7f, 0.66f);

    private readonly Dictionary<int, EntityNode> _nodes = new();
    private readonly List<int> _gone = new();
    private MatchSession _session = null!;
    private World _world = null!;
    private Picker _picker = null!;
    private Art _art = null!;
    private Node2D _entities = null!;
    private bool _revealAll;

    public TileMapLayer Tiles { get; private set; } = null!;
    public Vector2 CanvasOrigin { get; private set; }

    public void Build(MatchSession session, Art art, bool revealAll)
    {
        _session = session;
        _world = session.Simulation.World;
        _picker = new Picker(session.Simulation, session.LocalPlayer);
        _art = art;
        _revealAll = revealAll;
        BuildTerrain();
        CanvasOrigin = Tiles.MapToLocal(Vector2I.Zero) - Iso.ToCanvas(0.5f, 0.5f);
        _entities = new Node2D { YSortEnabled = true };
        AddChild(_entities);
        SyncAfterTick();
        session.AfterTick += _ => SyncAfterTick();
    }

    public Vector2 WorldToCanvas(float x, float y) => CanvasOrigin + Iso.ToCanvas(x, y);
    public Vector2 WorldToCanvas(Position at) => WorldToCanvas(at.X.Raw / (float)Fix.OneRaw, at.Y.Raw / (float)Fix.OneRaw);
    public Vector2 CanvasToWorld(Vector2 canvas) => Iso.ToWorld(canvas - CanvasOrigin);

    public EntityNode? NodeOf(int entity) => _nodes.GetValueOrDefault(entity);

    public int CountUnitsIn(Rect2 rect)
    {
        int count = 0;
        foreach (EntityNode node in _nodes.Values)
        {
            count += !node.IsBuilding && node.Visible && rect.HasPoint(node.Position) ? 1 : 0;
        }

        return count;
    }

    public void Interpolate(float fraction)
    {
        foreach (EntityNode node in _nodes.Values)
        {
            node.Interpolate(fraction);
        }
    }

    private void SyncAfterTick()
    {
        foreach (int id in _world.Tags)
        {
            Vector2 at = WorldToCanvas(_world.Positions.Get(id));
            if (_nodes.TryGetValue(id, out EntityNode? node))
            {
                node.MoveTo(at);
            }
            else
            {
                node = CreateNode(id);
                node.PlaceAt(at);
                _entities.AddChild(node);
                _nodes[id] = node;
            }

            node.Visible = _revealAll || _picker.IsOwn(id) || _world.ResourceNodes.Has(id) || _picker.IsVisible(id);
            if (node.IsBuilding)
            {
                node.SetUnfinished(_world.ConstructionSites.Has(id));
            }
        }

        RemoveGone();
    }

    private void RemoveGone()
    {
        _gone.Clear();
        foreach (int id in _nodes.Keys)
        {
            if (!_world.Tags.Has(id))
            {
                _gone.Add(id);
            }
        }

        foreach (int id in _gone)
        {
            _nodes[id].QueueFree();
            _nodes.Remove(id);
        }
    }

    private EntityNode CreateNode(int id)
    {
        if (_world.ResourceNodes.TryGet(id, out ResourceNode resource))
        {
            return EntityNode.ForUnit(_art.Sprite(resource.Kind == ResourceKind.Gas ? "gas" : "ore"), Colors.White);
        }

        Sprite sprite = _art.Sprite(_world.Tags.Get(id).TypeId);
        Color tint = _picker.IsOwn(id) ? Colors.White : EnemyTint;
        return _world.Footprints.TryGet(id, out BuildingFootprint footprint)
            ? EntityNode.ForBuilding(sprite, footprint, tint)
            : EntityNode.ForUnit(sprite, tint);
    }

    private void BuildTerrain()
    {
        Tiles = new TileMapLayer { TileSet = Art.BuildTileSet(), ZIndex = -1 };
        AddChild(Tiles);
        var noise = new FastNoiseLite { Frequency = 0.07f, Seed = 5 };
        for (int y = 0; y < _world.Map.Height; y++)
        {
            for (int x = 0; x < _world.Map.Width; x++)
            {
                Tiles.SetCell(new Vector2I(x, y), 0, Art.TerrainTile(x, y, _world.Map.IsBlocked(x, y), noise));
            }
        }
    }
}
